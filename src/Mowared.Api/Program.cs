using System.Text.Json.Serialization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Identity;
using Mowared.Api;
using Mowared.Application;
using Mowared.Application.Agent;
using Mowared.Application.Reading;
using Mowared.Domain;
using Mowared.Infrastructure;
using Npgsql;

var builder = WebApplication.CreateBuilder(args);

string Connection(string name) => builder.Configuration.GetConnectionString(name)
    ?? throw new InvalidOperationException($"Connection string '{name}' is missing.");

// "--setup-database" prepares the database and exits. Development does it on every start.
// "--reset-demo" empties the public demo first. It refuses to run anywhere else.
var publicDemo = builder.Configuration.IsPublicDemo();
var resetDemo = args.Contains("--reset-demo");
var setupOnly = resetDemo || args.Contains("--setup-database");
if (resetDemo && !publicDemo) throw new InvalidOperationException("--reset-demo deletes all data and needs PublicDemo=true.");
if (setupOnly || builder.Environment.IsDevelopment())
{
    if (resetDemo) await DatabaseSetup.DeleteEverythingAsync(Connection("Owner"));
    await DatabaseSetup.MigrateAsync(Connection("Owner"), Connection("App"));
    if ((publicDemo || builder.Environment.IsDevelopment()) && builder.Configuration["DemoPassword"] is { } password)
    {
        var hasher = new PasswordHasher<User>();
        await DatabaseSetup.SeedDemoAsync(Connection("Owner"), user => hasher.HashPassword(user, password), DateTimeOffset.UtcNow);
    }
    if (setupOnly) return;
}

builder.Services.AddDbContext<MowaredDbContext>((_, options) => options.UseMowaredDatabase(Connection("App")));
// Kept in the database, because a host may replace the disk on every restart and that would sign everyone out.
builder.Services.AddDataProtection().SetApplicationName("Mowared").PersistKeysToDbContext<MowaredDbContext>();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<PurchaseStore>();
builder.Services.AddScoped<PurchasingService>();
builder.Services.AddScoped<ApprovalService>();
builder.Services.AddScoped<RenewalService>();
builder.Services.AddHostedService<RenewalWorker>();
builder.Services.AddScoped<QuoteReader>();
builder.Services.AddScoped<QuoteReadingService>();
builder.Services.AddScoped<FileCopier>();
builder.Services.AddScoped<FileReadingService>();
builder.Services.AddSingleton(builder.Configuration.GetSection("Gemini").Get<GeminiOptions>() ?? new GeminiOptions());
builder.Services.AddHttpClient<GeminiModel>(http => http.Timeout = TimeSpan.FromSeconds(20));
builder.Services.AddTransient<ITextModel>(services => services.GetRequiredService<GeminiModel>());
builder.Services.AddTransient<IAgentModel>(services => services.GetRequiredService<GeminiModel>());
builder.Services.AddTransient<IFileModel>(services => services.GetRequiredService<GeminiModel>());
builder.Services.AddScoped<PurchasingAgent>();
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false); // 400, not 500, in Development too
builder.Services.AddValidation();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<KnownErrorHandler>();
builder.Services.AddOpenApi();
builder.AddMowaredAuthentication();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
if (app.Environment.IsDevelopment())
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "Mowared"));
else
    app.UseHsts();
app.UseHttpsRedirection();
app.UseSecurityHeaders();
app.UseStaticFiles();
app.UseAuthentication();
app.UseRateLimiter(); // after authentication, because one limit counts per user
app.UseAuthorization();

if (app.Environment.IsDevelopment()) app.MapOpenApi().AllowAnonymous();
app.MapGet("/health", async (MowaredDbContext db, CancellationToken cancellationToken) =>
        await db.Database.CanConnectAsync(cancellationToken)
            ? Results.Ok(new { status = "ok" })
            : Results.Json(new { status = "database unavailable" }, statusCode: StatusCodes.Status503ServiceUnavailable))
    .AllowAnonymous();
app.MapAuthentication();
app.MapUsers();
app.MapCatalogue();
app.MapPurchases();
app.MapInsights();
app.MapWebApp();

app.Run();

/// <summary>Expected errors get a clear status and message. Everything else stays a plain 500.</summary>
internal sealed class KnownErrorHandler(IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken cancellationToken)
    {
        var status = exception switch
        {
            DomainException => StatusCodes.Status400BadRequest,
            NotFoundException => StatusCodes.Status404NotFound,
            ConflictException => StatusCodes.Status409Conflict,
            ModelUnavailableException => StatusCodes.Status503ServiceUnavailable,
            _ when IsDatabaseUnavailable(exception) => StatusCodes.Status503ServiceUnavailable,
            _ => 0,
        };
        if (status == 0) return false;
        http.Response.StatusCode = status;
        return await problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            ProblemDetails = { Status = status, Detail = exception switch
            {
                ModelUnavailableException => "The message could not be read automatically.",
                _ when status == StatusCodes.Status503ServiceUnavailable => "The database is not available. Try again in a moment.",
                _ => exception.Message,
            } },
        });
    }

    /// <summary>EF Core wraps connection errors, so look through the inner exceptions.</summary>
    private static bool IsDatabaseUnavailable(Exception? exception)
    {
        for (; exception is not null; exception = exception.InnerException)
            if (exception is NpgsqlException { IsTransient: true }) return true;
        return false;
    }
}

public partial class Program;

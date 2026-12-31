using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Identity;
using Mowared.Api;
using Mowared.Domain;
using Mowared.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

string Connection(string name) => builder.Configuration.GetConnectionString(name)
    ?? throw new InvalidOperationException($"Connection string '{name}' is missing.");

// "dotnet run -- --setup-database" prepares the database and exits. Development does it on every start.
var setupOnly = args.Contains("--setup-database");
if (setupOnly || builder.Environment.IsDevelopment())
{
    await DatabaseSetup.MigrateAsync(Connection("Owner"), Connection("App"));
    if (builder.Environment.IsDevelopment() && builder.Configuration["DemoPassword"] is { } password)
    {
        var hasher = new PasswordHasher<User>();
        await DatabaseSetup.SeedDemoAsync(Connection("Owner"), user => hasher.HashPassword(user, password));
    }
    if (setupOnly) return;
}

builder.Services.AddDbContext<MowaredDbContext>((_, options) => options.UseMowaredDatabase(Connection("App")));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(allowIntegerValues: false)));
builder.Services.Configure<RouteHandlerOptions>(options => options.ThrowOnBadRequest = false); // 400, not 500, in Development too
builder.Services.AddValidation();
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<DomainExceptionHandler>();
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
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

if (app.Environment.IsDevelopment()) app.MapOpenApi().AllowAnonymous();
app.MapGet("/health", async (MowaredDbContext db, CancellationToken cancellationToken) =>
        await db.Database.CanConnectAsync(cancellationToken)
            ? Results.Ok(new { status = "ok" })
            : Results.Json(new { status = "database unavailable" }, statusCode: StatusCodes.Status503ServiceUnavailable))
    .AllowAnonymous();
app.MapAuthentication();
app.MapUsers();

app.Run();

/// <summary>Broken business rules become 400 with their message. Everything else stays a plain 500.</summary>
internal sealed class DomainExceptionHandler(IProblemDetailsService problems) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(HttpContext http, Exception exception, CancellationToken cancellationToken)
    {
        if (exception is not DomainException) return false;
        http.Response.StatusCode = StatusCodes.Status400BadRequest;
        return await problems.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = http,
            ProblemDetails = { Status = StatusCodes.Status400BadRequest, Detail = exception.Message },
        });
    }
}

public partial class Program;

using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Mowared.Domain;
using Mowared.Infrastructure;

namespace Mowared.Api;

public sealed record SignInRequest(string? Email, string? Password);
public sealed record DemoResponse(string? Password);
public sealed record UserResponse(Guid Id, string Email, string DisplayName, UserRole Role, bool IsActive)
{
    public static UserResponse From(User user) => new(user.Id, user.Email, user.DisplayName, user.Role, user.IsActive);
}

public static class Authentication
{
    public const string SignInLimit = "sign-in";
    public const string ReadingLimit = "reading";
    public const string AgentLimit = "agent";
    private const string ContractorClaim = "contractor_id";
    private const string StampClaim = "security_stamp";

    private sealed record SignInRow(Guid UserId, Guid ContractorId);

    public static void AddMowaredAuthentication(this WebApplicationBuilder builder)
    {
        builder.Services.AddScoped<CurrentUser>();
        builder.Services.AddScoped<ITenantContext>(services => services.GetRequiredService<CurrentUser>());
        builder.Services.AddSingleton<PasswordHasher<User>>();

        builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
        {
            options.Cookie.Name = "__Host-mowared";
            options.Cookie.HttpOnly = true;                         // JavaScript cannot read it
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always; // never sent over plain HTTP
            options.Cookie.SameSite = SameSiteMode.Strict;          // other sites cannot make requests with it
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.SlidingExpiration = true;
            options.Events.OnValidatePrincipal = ValidateAsync;
            // An API answers with a status code instead of redirecting to a login page.
            options.Events.OnRedirectToLogin = context => Status(context, StatusCodes.Status401Unauthorized);
            options.Events.OnRedirectToAccessDenied = context => Status(context, StatusCodes.Status403Forbidden);
        });

        // Closed by default: an endpoint without its own rule still requires a signed-in user.
        builder.Services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        var permits = builder.Configuration.GetValue("SignIn:AttemptsPerMinute", 10);
        var runs = builder.Configuration.GetValue("Gemini:AgentRunsPerMinute", 3);
        var readings = builder.Configuration.GetValue("Gemini:ReadingsPerMinute", 6);
        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            options.AddPolicy(SignInLimit, http => RateLimitPartition.GetFixedWindowLimiter(
                http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = permits, Window = TimeSpan.FromMinutes(1) }));
            // Every reading costs a call to the model, which allows only about 15 a minute for free.
            foreach (var (name, limit) in new[] { (ReadingLimit, readings), (AgentLimit, runs) })
                options.AddPolicy(name, http => RateLimitPartition.GetFixedWindowLimiter(
                    http.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? "nobody",
                    _ => new FixedWindowRateLimiterOptions { PermitLimit = limit, Window = TimeSpan.FromMinutes(1) }));
        });
    }

    /// <summary>One shared site with invented data that anyone may enter. Emptied every night.</summary>
    public static bool IsPublicDemo(this IConfiguration configuration) => configuration.GetValue("PublicDemo", false);

    private static Task Status(RedirectContext<CookieAuthenticationOptions> context, int status)
    {
        context.Response.StatusCode = status;
        return Task.CompletedTask;
    }

    /// <summary>Runs on every request, so a deactivated user loses access immediately.</summary>
    private static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        var services = context.HttpContext.RequestServices;
        var current = services.GetRequiredService<CurrentUser>();
        var claims = context.Principal!;

        if (Guid.TryParse(claims.FindFirstValue(ClaimTypes.NameIdentifier), out var userId)
            && Guid.TryParse(claims.FindFirstValue(ContractorClaim), out var contractorId)
            && Guid.TryParse(claims.FindFirstValue(StampClaim), out var stamp))
        {
            current.Enter(contractorId);
            var user = await services.GetRequiredService<MowaredDbContext>().Users
                .SingleOrDefaultAsync(u => u.Id == userId, context.HttpContext.RequestAborted);
            if (user is { IsActive: true } && user.SecurityStamp == stamp && claims.IsInRole(user.Role.ToString()))
            {
                current.Confirm(user);
                return;
            }
        }

        current.Clear();
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync();
    }

    public static void MapAuthentication(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/auth").WithTags("Authentication");
        group.MapPost("/sign-in", SignInAsync).AllowAnonymous().RequireRateLimiting(SignInLimit);
        group.MapPost("/sign-out", async (HttpContext http, CurrentUser current, MowaredDbContext db, IConfiguration configuration) =>
        {
            // Also makes copies of the cookie useless, on every device. In the public demo everyone shares
            // three accounts, so one visitor leaving must not sign the others out.
            if (!configuration.IsPublicDemo())
            {
                current.User.EndSessions();
                await db.SaveChangesAsync(http.RequestAborted);
            }
            await http.SignOutAsync();
            return TypedResults.NoContent();
        });
        // The public demo's password is public on purpose. Everywhere else this is null.
        group.MapGet("/demo", (IConfiguration configuration) =>
            TypedResults.Ok(new DemoResponse(configuration.IsPublicDemo() ? configuration["DemoPassword"] : null))).AllowAnonymous();
        group.MapGet("/me", (CurrentUser current) => TypedResults.Ok(UserResponse.From(current.User)));
    }

    private static async Task<Results<Ok<UserResponse>, ProblemHttpResult>> SignInAsync(
        SignInRequest request, HttpContext http, MowaredDbContext db, CurrentUser current,
        PasswordHasher<User> hasher, CancellationToken cancellationToken)
    {
        var email = request.Email?.Trim().ToLowerInvariant() ?? "";
        if (email.Contains('\0')) email = ""; // PostgreSQL rejects NUL; no real account has one
        var password = request.Password ?? "";

        // The contractor is unknown before sign-in, so one narrow database function finds it.
        current.Clear();
        var row = await db.Database
            .SqlQuery<SignInRow>($"SELECT user_id, contractor_id FROM find_sign_in({email})")
            .SingleOrDefaultAsync(cancellationToken);

        User? user = null;
        if (row is not null)
        {
            current.Enter(row.ContractorId);
            user = await db.Users.SingleOrDefaultAsync(u => u.Id == row.UserId, cancellationToken);
        }

        // Always do the slow hash, so response time does not reveal which emails exist.
        var result = hasher.VerifyHashedPassword(null!, user?.PasswordHash ?? DummyHash.Value, password);
        if (user is not { IsActive: true, PasswordHash: not null } || result == PasswordVerificationResult.Failed)
        {
            current.Clear();
            return TypedResults.Problem("Email or password is incorrect.", statusCode: StatusCodes.Status401Unauthorized);
        }

        var identity = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ContractorClaim, user.ContractorId.ToString()),
            new Claim(StampClaim, user.SecurityStamp.ToString()),
            new Claim(ClaimTypes.Role, user.Role.ToString()),
        ], CookieAuthenticationDefaults.AuthenticationScheme);
        await http.SignInAsync(new ClaimsPrincipal(identity));
        return TypedResults.Ok(UserResponse.From(user));
    }

    private static readonly Lazy<string> DummyHash =
        new(() => new PasswordHasher<User>().HashPassword(null!, Guid.NewGuid().ToString()));
}

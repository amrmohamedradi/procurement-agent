using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Mowared.Domain;
using Mowared.Infrastructure;
using Npgsql;

namespace Mowared.Api;

public sealed record CreateUserRequest(
    [property: Required, EmailAddress, MaxLength(254)] string Email,
    [property: Required, MaxLength(100)] string DisplayName,
    [property: Required, EnumDataType(typeof(UserRole))] UserRole? Role,
    [property: Required, MinLength(12), MaxLength(128)] string Password);

/// <summary>Managers run their own team. The contractor always comes from the session, never from the request.</summary>
public static class UserEndpoints
{
    public static void MapUsers(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/users").WithTags("Users")
            .RequireAuthorization(Roles.Managers);
        group.MapGet("/", async (MowaredDbContext db, CancellationToken cancellationToken) =>
            (await db.Users.AsNoTracking().OrderBy(u => u.Email).ToListAsync(cancellationToken)).Select(UserResponse.From));
        // In the public demo anyone can be the manager, and could lock everyone else out.
        var changes = group.MapGroup("").AddEndpointFilter(async (context, next) =>
            context.HttpContext.RequestServices.GetRequiredService<IConfiguration>().IsPublicDemo()
                ? TypedResults.Problem("Accounts cannot be changed in the public demo.", statusCode: StatusCodes.Status403Forbidden)
                : await next(context));
        changes.MapPost("/", CreateAsync);
        changes.MapPost("/{id:guid}/deactivate", DeactivateAsync);
    }

    private static async Task<Results<Created<UserResponse>, ProblemHttpResult>> CreateAsync(
        CreateUserRequest request, MowaredDbContext db, CurrentUser current, PasswordHasher<User> hasher,
        TimeProvider clock, CancellationToken cancellationToken)
    {
        var user = new User(current.User.ContractorId, request.Email, request.DisplayName, request.Role!.Value);
        user.SetPasswordHash(hasher.HashPassword(user, request.Password));
        var details = JsonSerializer.Serialize(new { user.Email, Role = user.Role.ToString() });
        db.AddRange(user, new AuditEntry(current.User, "user.created", user, details, clock.GetUtcNow()));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return TypedResults.Problem("This email is already in use.", statusCode: StatusCodes.Status409Conflict);
        }
        return TypedResults.Created($"/api/users/{user.Id}", UserResponse.From(user));
    }

    private static async Task<Results<NoContent, NotFound, UnauthorizedHttpResult>> DeactivateAsync(
        Guid id, MowaredDbContext db, CurrentUser current, TimeProvider clock, CancellationToken cancellationToken)
    {
        if (id == current.User.Id) throw new DomainException("You cannot deactivate your own account.");

        // Lock the active managers, always in the same order. Without this, two managers could
        // deactivate each other at the same moment and leave the contractor with none.
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var managers = await db.Database.SqlQuery<Guid>($"""
            SELECT id FROM users
            WHERE contractor_id = {current.User.ContractorId} AND role = 'Manager' AND is_active
            ORDER BY id FOR UPDATE
            """).ToListAsync(cancellationToken);
        if (!managers.Contains(current.User.Id)) return TypedResults.Unauthorized();

        var user = await db.Users.SingleOrDefaultAsync(u => u.Id == id, cancellationToken);
        if (user is null) return TypedResults.NotFound();
        if (user.IsActive)
        {
            user.Deactivate();
            db.Add(new AuditEntry(current.User, "user.deactivated", user, "{}", clock.GetUtcNow()));
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        return TypedResults.NoContent();
    }
}

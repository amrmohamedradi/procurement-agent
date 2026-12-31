using Microsoft.EntityFrameworkCore;
using Mowared.Domain;
using Npgsql;

namespace Mowared.Infrastructure;

/// <summary>
/// Runs with the owner connection, which bypasses row-level security. The running app never uses it:
/// it signs in as a separate login that owns nothing and cannot disable the protections.
/// </summary>
public static class DatabaseSetup
{
    public static MowaredDbContext OpenAsOwner(string ownerConnection, Guid? contractorId = null) =>
        new(new DbContextOptionsBuilder<MowaredDbContext>().UseMowaredDatabase(ownerConnection).Options,
            new FixedTenant(contractorId));

    public static async Task MigrateAsync(string ownerConnection, string appConnection)
    {
        await using (var db = OpenAsOwner(ownerConnection))
            await db.Database.MigrateAsync();

        var login = new NpgsqlConnectionStringBuilder(appConnection);
        await using var connection = new NpgsqlConnection(ownerConnection);
        await connection.OpenAsync();

        // Role statements take no parameters, so PostgreSQL's own format() does the quoting.
        await using var build = new NpgsqlCommand("""
            SELECT format(CASE WHEN EXISTS (SELECT 1 FROM pg_roles WHERE rolname = @name)
                THEN 'ALTER ROLE %1$I LOGIN PASSWORD %2$L; GRANT mowared_app TO %1$I'
                ELSE 'CREATE ROLE %1$I LOGIN PASSWORD %2$L IN ROLE mowared_app' END, @name, @password)
            """, connection);
        build.Parameters.AddWithValue("name", login.Username ?? throw new ArgumentException("The app connection needs a username."));
        build.Parameters.AddWithValue("password", login.Password ?? throw new ArgumentException("The app connection needs a password."));
        var sql = (string)(await build.ExecuteScalarAsync())!;

        await using var apply = new NpgsqlCommand(sql, connection);
        await apply.ExecuteNonQueryAsync();
    }

    /// <summary>Deletes everything. Only the public demo calls it, so that each day starts with fresh, unexpired quotes.</summary>
    public static async Task DeleteEverythingAsync(string ownerConnection)
    {
        await using var connection = new NpgsqlConnection(ownerConnection);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(
            "DROP SCHEMA public CASCADE; CREATE SCHEMA public; GRANT USAGE ON SCHEMA public TO PUBLIC", connection);
        await command.ExecuteNonQueryAsync();
    }

    /// <summary>Two demo contractors with one user per role and sample purchases. Skips what already exists.</summary>
    public static async Task SeedDemoAsync(string ownerConnection, Func<User, string> hashPassword, DateTimeOffset now)
    {
        foreach (var (name, domain) in new[] { ("Nile Build", "nile.test"), ("Delta Contracting", "delta.test") })
        {
            Guid? existing;
            await using (var search = OpenAsOwner(ownerConnection))
                existing = await search.Users.IgnoreQueryFilters().Where(u => u.Email == $"manager@{domain}")
                    .Select(u => (Guid?)u.ContractorId).SingleOrDefaultAsync();

            var contractor = existing is null ? new Contractor(name) : null;
            await using var db = OpenAsOwner(ownerConnection, existing ?? contractor!.Id);
            if (contractor is null)
            {
                contractor = await db.Contractors.SingleAsync();
            }
            else
            {
                db.Add(contractor);
                foreach (var (mailbox, role) in new[]
                         {
                             ("engineer", UserRole.SiteEngineer), ("officer", UserRole.ProcurementOfficer), ("manager", UserRole.Manager),
                         })
                {
                    var user = new User(contractor.Id, $"{mailbox}@{domain}", $"{name} {mailbox}", role);
                    user.SetPasswordHash(hashPassword(user));
                    db.Add(user);
                }
                await db.SaveChangesAsync();
            }

            if (await db.Materials.AnyAsync()) continue;
            Task<User> Person(string mailbox) => db.Users.SingleAsync(u => u.Email == $"{mailbox}@{domain}");
            DemoData.AddTo(db, contractor, await Person("engineer"), await Person("officer"), await Person("manager"), now);
            await db.SaveChangesAsync();
        }
    }

    private sealed record FixedTenant(Guid? ContractorId) : ITenantContext;
}

using Microsoft.EntityFrameworkCore;
using Mowared.Domain;
using Npgsql;
using static Mowared.Integration.Tests.Scenario;

namespace Mowared.Integration.Tests;

/// <summary>Everything here connects as the app's own login and uses paths that skip EF Core's filters.</summary>
[Collection("database")]
public class RowSecurityTests(DatabaseFixture fixture)
{
    [Fact]
    public async Task Raw_sql_sees_only_the_current_contractor()
    {
        var (mine, _) = (await SaveAsync(fixture), await SaveAsync(fixture));
        await using var db = fixture.Open(mine.Contractor.Id);
        var owners = await db.Database.SqlQuery<Guid>($"SELECT contractor_id FROM quotes").ToListAsync();
        Assert.Equal([mine.Contractor.Id], owners);
    }

    [Fact]
    public async Task Reload_cannot_fetch_another_contractors_row()
    {
        var (mine, theirs) = (await SaveAsync(fixture), await SaveAsync(fixture));
        await using var db = fixture.Open(mine.Contractor.Id);
        var forged = new Supplier(mine.Contractor.Id, "forged", "x@example.test");
        typeof(TenantEntity).GetProperty(nameof(TenantEntity.Id))!.SetValue(forged, theirs.Supplier.Id);
        db.Attach(forged);
        await db.Entry(forged).ReloadAsync();
        Assert.Equal(EntityState.Detached, db.Entry(forged).State);
        Assert.Equal("forged", forged.Name);
    }

    [Fact]
    public async Task Raw_update_cannot_touch_another_contractor()
    {
        var (mine, theirs) = (await SaveAsync(fixture), await SaveAsync(fixture));
        await using var db = fixture.Open(mine.Contractor.Id);
        Assert.Equal(0, await db.Database.ExecuteSqlAsync($"UPDATE suppliers SET name = 'x' WHERE id = {theirs.Supplier.Id}"));
        await Denied(() => db.Database.ExecuteSqlAsync(
            $"UPDATE suppliers SET contractor_id = {theirs.Contractor.Id} WHERE id = {mine.Supplier.Id}"));
    }

    [Fact]
    public async Task Pooled_connection_forgets_the_previous_contractor()
    {
        var s = await SaveAsync(fixture);
        await using (var first = fixture.Open(s.Contractor.Id))
            Assert.Single(await first.Quotes.ToListAsync());
        await using var next = fixture.Open(null);
        Assert.Equal(0, await next.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM quotes").SingleAsync());
    }

    [Theory]
    [InlineData("ALTER TABLE decisions DISABLE TRIGGER ALL")]
    [InlineData("ALTER TABLE quotes DISABLE ROW LEVEL SECURITY")]
    [InlineData("SET session_replication_role = replica")]
    [InlineData("SET ROLE mowared")]
    [InlineData("UPDATE decisions SET kind = 'Approved'")]
    [InlineData("DELETE FROM audit_entries")]
    [InlineData("UPDATE users SET role = 'Manager'")]
    [InlineData("DELETE FROM data_protection_keys")]
    [InlineData("INSERT INTO contractors (id, name, vat_rate) VALUES (gen_random_uuid(), 'x', 0)")]
    public async Task App_login_cannot_weaken_the_protections(string sql)
    {
        await using var db = fixture.Open(null);
        await Denied(() => db.Database.ExecuteSqlRawAsync(sql));
    }

    [Fact]
    public async Task Every_table_is_limited_to_the_current_contractor()
    {
        await using var db = fixture.OpenAsOwner();
        var unprotected = await db.Database.SqlQuery<string>($"""
            SELECT c.relname::text AS "Value" FROM pg_class c
            WHERE c.relnamespace = 'public'::regnamespace AND c.relkind = 'r' AND c.relname NOT IN ('__EFMigrationsHistory', 'data_protection_keys')
              AND NOT (c.relrowsecurity AND EXISTS (
                  SELECT 1 FROM pg_policy p WHERE p.polrelid = c.oid AND p.polcmd = '*'
                    AND pg_get_expr(p.polqual, c.oid) = pg_get_expr(p.polwithcheck, c.oid)
                    AND pg_get_expr(p.polqual, c.oid) LIKE
                        CASE c.relname WHEN 'contractors' THEN '(id = %' ELSE '(contractor_id = %' END || 'app.contractor_id%'))
            """).ToListAsync();
        Assert.Empty(unprotected);
    }

    [Fact]
    public async Task Temporary_table_cannot_fool_the_approval_trigger()
    {
        var s = await SaveAsync(fixture);
        await using var db = fixture.Open(s.Contractor.Id);
        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.Database.ExecuteSqlAsync($"CREATE TEMP TABLE users ON COMMIT DROP AS SELECT id, contractor_id, 'Manager'::text AS role, true AS is_active FROM public.users");
        var error = await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlAsync($"""
            INSERT INTO decisions (id, contractor_id, request_id, draft_id, decided_by_user_id, kind, decided_at)
            VALUES ({Guid.NewGuid()}, {s.Contractor.Id}, {s.Request.Id}, {s.Draft.Id}, {s.Officer.Id}, 'Approved', {Now})
            """));
        Assert.Equal(PostgresErrorCodes.CheckViolation, error.SqlState);
    }

    private static async Task Denied(Func<Task> action) =>
        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, (await Assert.ThrowsAsync<PostgresException>(action)).SqlState);
}

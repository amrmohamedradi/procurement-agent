using Microsoft.EntityFrameworkCore;
using Mowared.Domain;
using Npgsql;
using static Mowared.Integration.Tests.Scenario;

namespace Mowared.Integration.Tests;

/// <summary>Raw SQL is used on purpose: these rules must hold when the C# code is skipped.</summary>
[Collection("database")]
public class DatabaseRuleTests(DatabaseFixture fixture)
{
    private async Task<int> InsertDecision(Scenario s, Guid userId, string kind = "Approved", DateTimeOffset? at = null, Guid? contractorId = null)
    {
        await using var db = fixture.OpenAsOwner();
        return await db.Database.ExecuteSqlAsync($"""
            INSERT INTO decisions (id, contractor_id, request_id, draft_id, decided_by_user_id, kind, decided_at)
            VALUES ({Guid.NewGuid()}, {contractorId ?? s.Contractor.Id}, {s.Request.Id}, {s.Draft.Id}, {userId}, {kind}, {at ?? Now})
            """);
    }

    private static async Task Rejects(string sqlState, Func<Task> action) =>
        Assert.Equal(sqlState, (await Assert.ThrowsAsync<PostgresException>(action)).SqlState);

    [Fact]
    public async Task Approved_purchase_is_saved_and_read_back()
    {
        var s = await SaveAsync(fixture);
        await using (var db = fixture.Open(s.Contractor.Id))
        {
            var decision = new Decision(s.Draft, s.Manager, DecisionKind.Approved, "ok", Now);
            var order = new PurchaseOrder(decision, Now);
            db.AddRange(decision, order, new AuditEntry(s.Manager, "approved", order, "{}", Now));
            await db.SaveChangesAsync();
        }

        await using var read = fixture.Open(s.Contractor.Id);
        Assert.Equal(s.Draft.Id, (await read.PurchaseOrders.SingleAsync()).DraftId);
        Assert.Equal(1_752_800m, (await read.PurchaseDrafts.SingleAsync()).Total);
        Assert.Equal(s.Quote.Terms, (await read.Quotes.SingleAsync()).Terms);
    }

    [Fact]
    public async Task Officer_cannot_approve()
    {
        var s = await SaveAsync(fixture);
        await Rejects(PostgresErrorCodes.CheckViolation, () => InsertDecision(s, s.Officer.Id));
    }

    [Fact]
    public async Task Deactivated_manager_cannot_approve()
    {
        var s = await SaveAsync(fixture);
        await using var db = fixture.Open(s.Contractor.Id);
        (await db.Users.SingleAsync(u => u.Id == s.Manager.Id)).Deactivate();
        await db.SaveChangesAsync();
        await Rejects(PostgresErrorCodes.CheckViolation, () => InsertDecision(s, s.Manager.Id));
    }

    [Fact]
    public async Task Expired_quote_cannot_be_approved()
    {
        var s = await SaveAsync(fixture);
        await Rejects(PostgresErrorCodes.CheckViolation, () => InsertDecision(s, s.Manager.Id, at: Now.AddDays(2)));
    }

    [Fact]
    public async Task Draft_gets_only_one_decision()
    {
        var s = await SaveAsync(fixture);
        await InsertDecision(s, s.Manager.Id, "Rejected");
        await Rejects(PostgresErrorCodes.UniqueViolation, () => InsertDecision(s, s.Manager.Id));
    }

    [Theory]
    [InlineData("Approved", PostgresErrorCodes.ForeignKeyViolation)]
    [InlineData("Rejected", PostgresErrorCodes.CheckViolation)]
    public async Task Rejected_draft_cannot_become_an_order(string claimedKind, string expected)
    {
        var s = await SaveAsync(fixture);
        await InsertDecision(s, s.Manager.Id, "Rejected");
        await using var db = fixture.OpenAsOwner();
        await Rejects(expected, () => db.Database.ExecuteSqlAsync($"""
            INSERT INTO purchase_orders (id, contractor_id, request_id, draft_id, decision_id, decision_kind, issued_at)
            SELECT {Guid.NewGuid()}, contractor_id, request_id, draft_id, id, {claimedKind}, {Now}
            FROM decisions WHERE draft_id = {s.Draft.Id}
            """));
    }

    [Theory]
    [InlineData("UPDATE purchase_drafts SET total = 1")]
    [InlineData("DELETE FROM decisions")]
    [InlineData("UPDATE purchase_orders SET issued_at = now()")]
    [InlineData("DELETE FROM audit_entries")]
    [InlineData("UPDATE quotes SET terms_unit_price = 1")]
    [InlineData("DELETE FROM deliveries")]
    [InlineData("UPDATE supplier_messages SET text = 'x'")]
    [InlineData("TRUNCATE audit_entries")]
    public async Task History_cannot_be_rewritten(string sql)
    {
        await using var db = fixture.OpenAsOwner();
        await Rejects(PostgresErrorCodes.RestrictViolation, () => db.Database.ExecuteSqlRawAsync(sql));
    }

    [Theory]
    [InlineData("Agent", null, PostgresErrorCodes.CheckViolation)]         // automatic, but nothing to compare it with
    [InlineData("Agent", "other", PostgresErrorCodes.ForeignKeyViolation)] // another contractor's message
    public async Task An_automatic_quote_needs_a_message_of_the_same_rfq(string recordedBy, string? message, string expected)
    {
        var (mine, theirs) = (await SaveAsync(fixture), await SaveAsync(fixture));
        var text = new SupplierMessage(theirs.Rfq, "x", Now);
        await using (var other = fixture.OpenAsOwner(theirs.Contractor.Id)) { other.Add(text); await other.SaveChangesAsync(); }
        Guid? messageId = message is null ? null : text.Id;
        await using var db = fixture.OpenAsOwner();
        await Rejects(expected, () => db.Database.ExecuteSqlAsync($"""
            INSERT INTO quotes (id, contractor_id, request_id, rfq_id, received_at, recorded_by, message_id)
            VALUES ({Guid.NewGuid()}, {mine.Contractor.Id}, {mine.Request.Id}, {mine.Rfq.Id}, {Now}, {recordedBy}, {messageId})
            """));
    }

    // These use the owner connection so that EF Core's own protection is tested without row security behind it.
    [Fact]
    public async Task Contractor_cannot_read_another_contractors_rows()
    {
        var (mine, theirs) = (await SaveAsync(fixture), await SaveAsync(fixture));
        await using var db = fixture.OpenAsOwner(mine.Contractor.Id);
        Assert.Equal(mine.Quote.Id, (await db.Quotes.SingleAsync()).Id);
        Assert.Null(await db.Quotes.FirstOrDefaultAsync(q => q.Id == theirs.Quote.Id));
        Assert.Equal(mine.Contractor.Id, (await db.Contractors.SingleAsync()).Id);
    }

    [Fact]
    public async Task Without_a_contractor_nothing_is_visible()
    {
        await SaveAsync(fixture);
        await using var db = fixture.Open(null);
        Assert.Empty(await db.Quotes.ToListAsync());
        Assert.Empty(await db.Contractors.ToListAsync());
    }

    [Fact]
    public async Task Contractor_cannot_write_into_another_contractor()
    {
        var (mine, theirs) = (await SaveAsync(fixture), await SaveAsync(fixture));
        await using var db = fixture.OpenAsOwner(mine.Contractor.Id);
        db.Add(new Supplier(theirs.Contractor.Id, "Intruder", "x@example.test"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Foreign_keys_cannot_cross_contractors()
    {
        var (mine, theirs) = (await SaveAsync(fixture), await SaveAsync(fixture));
        await using var db = fixture.OpenAsOwner();
        await Rejects(PostgresErrorCodes.ForeignKeyViolation, () => db.Database.ExecuteSqlAsync($"""
            INSERT INTO rfqs (id, contractor_id, request_id, supplier_id, round, sent_at)
            VALUES ({Guid.NewGuid()}, {mine.Contractor.Id}, {mine.Request.Id}, {theirs.Supplier.Id}, 1, {Now})
            """));
    }

    [Fact]
    public async Task Row_cannot_be_taken_over_by_claiming_its_id()
    {
        var (mine, theirs) = (await SaveAsync(fixture), await SaveAsync(fixture));
        await using (var db = fixture.OpenAsOwner(mine.Contractor.Id))
        {
            db.Update(ForgedCopy(mine, theirs));
            await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => db.SaveChangesAsync());
        }

        await using var read = fixture.Open(theirs.Contractor.Id);
        Assert.Equal("Supplier A", (await read.Suppliers.SingleAsync()).Name);
    }

    /// <summary>Claims to be ours, but carries the id of another contractor's supplier.</summary>
    private static Supplier ForgedCopy(Scenario mine, Scenario theirs)
    {
        var forged = new Supplier(mine.Contractor.Id, "Taken over", "x@example.test");
        typeof(TenantEntity).GetProperty(nameof(TenantEntity.Id))!.SetValue(forged, theirs.Supplier.Id);
        return forged;
    }

    [Fact]
    public async Task Expiry_is_checked_when_draft_and_decision_share_one_statement()
    {
        var s = await SaveAsync(fixture);
        var draftId = Guid.NewGuid();
        await using var db = fixture.OpenAsOwner();
        await Rejects(PostgresErrorCodes.CheckViolation, () => db.Database.ExecuteSqlAsync($"""
            WITH draft AS (
                INSERT INTO purchase_drafts (id, contractor_id, request_id, quote_id, quantity, unit, goods_before_vat,
                    vat, delivery, total, delivery_date, payment_terms, valid_until, created_at)
                SELECT {draftId}, contractor_id, request_id, quote_id, quantity, unit, goods_before_vat,
                    vat, delivery, total, delivery_date, payment_terms, valid_until, created_at
                FROM purchase_drafts WHERE id = {s.Draft.Id})
            INSERT INTO decisions (id, contractor_id, request_id, draft_id, decided_by_user_id, kind, decided_at)
            VALUES ({Guid.NewGuid()}, {s.Contractor.Id}, {s.Request.Id}, {draftId}, {s.Manager.Id}, 'Approved', {Now.AddDays(3)})
            """));
    }

    [Fact]
    public async Task Approval_waiting_on_a_deactivation_is_rejected()
    {
        var s = await SaveAsync(fixture);
        await using var db = fixture.Open(s.Contractor.Id);
        await using var transaction = await db.Database.BeginTransactionAsync();
        (await db.Users.SingleAsync(u => u.Id == s.Manager.Id)).Deactivate();
        await db.SaveChangesAsync();

        var approval = InsertDecision(s, s.Manager.Id);
        Assert.NotSame(approval, await Task.WhenAny(approval, Task.Delay(500))); // blocked by the row lock
        await transaction.CommitAsync();
        await Rejects(PostgresErrorCodes.CheckViolation, () => approval);
    }

    [Fact]
    public async Task Two_simultaneous_decisions_leave_exactly_one()
    {
        var s = await SaveAsync(fixture);
        var attempts = new[] { InsertDecision(s, s.Manager.Id), InsertDecision(s, s.Manager.Id, "Rejected") };
        await Assert.ThrowsAsync<PostgresException>(() => Task.WhenAll(attempts));
        await using var db = fixture.Open(s.Contractor.Id);
        Assert.Single(await db.Decisions.ToListAsync());
    }
}

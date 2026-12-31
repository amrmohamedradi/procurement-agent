using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Mowared.Application.Reading;
using Mowared.Domain;
using Mowared.Infrastructure;
using Npgsql;

namespace Mowared.Application;

public sealed record CurrentOffers(Contractor Contractor, IReadOnlyList<RankedOffer> Ranked);

/// <summary>Database steps shared by PurchasingService and ApprovalService.</summary>
public sealed partial class PurchaseStore(MowaredDbContext db, TimeProvider clock)
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // keeps Arabic readable
    };

    public MowaredDbContext Db => db;
    public DateTimeOffset Now => clock.GetUtcNow();

    /// <summary>
    /// Changes to one purchase run one at a time. Without this, a new quote could arrive between
    /// checking a draft and approving it. The lock ends with the transaction.
    /// </summary>
    public async Task<IDbContextTransaction> LockAsync(Guid requestId, CancellationToken cancellationToken)
    {
        var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtextextended({requestId.ToString()}, 0))", cancellationToken);
        return transaction;
    }

    public void Audit(Actor actor, string action, TenantEntity target, object data, DateTimeOffset now) =>
        db.Add(new AuditEntry(actor, action, target, JsonSerializer.Serialize(data, Json), now));

    public void AuditReading(Actor actor, SupplierMessage message, string supplier, QuoteReading reading, DateTimeOffset now) =>
        Audit(actor, "quote.read", message, new { supplier, terms = reading.Terms, check = reading.Check, quotes = reading.Quotes, usage = reading.Usage }, now);

    public async Task SaveAsync(CancellationToken cancellationToken, string conflict = "This was already done.", string? blocked = null)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new ConflictException(conflict);
        }
        catch (DbUpdateException e) when (blocked is not null && e.InnerException is PostgresException { SqlState: PostgresErrorCodes.CheckViolation })
        {
            throw new ConflictException(blocked);
        }
    }

    public async Task<MaterialRequest> GetRequestAsync(Guid id, CancellationToken cancellationToken) =>
        await db.MaterialRequests.SingleOrDefaultAsync(r => r.Id == id, cancellationToken) ?? throw new NotFoundException("Request");

    public Task<string> SupplierNameAsync(Guid rfqId, CancellationToken cancellationToken) =>
        (from rfq in db.Rfqs where rfq.Id == rfqId join supplier in db.Suppliers on rfq.SupplierId equals supplier.Id select supplier.Name).SingleAsync(cancellationToken);

    public async Task RequireNotOrderedAsync(Guid requestId, CancellationToken cancellationToken)
    {
        if (await db.PurchaseOrders.AnyAsync(o => o.RequestId == requestId, cancellationToken))
            throw new ConflictException("This request has already been ordered.");
    }

    public Task<PurchaseDraft?> FindPendingDraftAsync(Guid requestId, CancellationToken cancellationToken) =>
        db.PurchaseDrafts.SingleOrDefaultAsync(
            d => d.RequestId == requestId && !db.Decisions.Any(x => x.DraftId == d.Id), cancellationToken);

    /// <summary>The newest quote from each supplier, ranked by the fixed rules in the domain.</summary>
    public async Task<CurrentOffers> RankOffersAsync(MaterialRequest request, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var contractor = await db.Contractors.SingleAsync(cancellationToken);
        var rows = await (
            from quote in db.Quotes
            join rfq in db.Rfqs on quote.RfqId equals rfq.Id
            where quote.RequestId == request.Id
            select new { Quote = quote, rfq.SupplierId, rfq.Round }).ToListAsync(cancellationToken);
        var newest = rows.GroupBy(r => r.SupplierId)
            .Select(g => g.OrderByDescending(r => r.Round).ThenByDescending(r => r.Quote.ReceivedAt).ThenByDescending(r => r.Quote.Id).First())
            .ToList();

        var supplierIds = newest.Select(r => r.SupplierId).ToList();
        var today = CairoTime.Today(now);
        // An order that is overdue and still not delivered counts as late. Otherwise never
        // delivering would look better than delivering late.
        var records = await (
            from order in db.PurchaseOrders
            join draft in db.PurchaseDrafts on order.DraftId equals draft.Id
            join quote in db.Quotes on draft.QuoteId equals quote.Id
            join rfq in db.Rfqs on quote.RfqId equals rfq.Id
            from delivery in db.Deliveries.Where(d => d.OrderId == order.Id).DefaultIfEmpty()
            where supplierIds.Contains(rfq.SupplierId) && (delivery != null || draft.DeliveryDate < today)
            group delivery != null && delivery.DeliveredOn <= draft.DeliveryDate by rfq.SupplierId into g
            select new { SupplierId = g.Key, Total = g.Count(), OnTime = g.Count(onTime => onTime) })
            .ToDictionaryAsync(x => x.SupplierId, x => new DeliveryRecord(x.OnTime, x.Total), cancellationToken);

        var offers = newest.Select(r => new Offer(r.Quote, r.SupplierId, records.GetValueOrDefault(r.SupplierId, DeliveryRecord.None)));
        return new CurrentOffers(contractor, Comparison.Rank(request, offers, contractor.VatRate, now));
    }
}

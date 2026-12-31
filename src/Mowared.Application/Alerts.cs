using Microsoft.EntityFrameworkCore;
using Mowared.Domain;

namespace Mowared.Application;

public enum AlertKind { DeliveryOverdue, DraftExpired, DraftExpiring, MessageNeedsPerson, MessageWaiting, PriceFar, QuoteExpiring }

/// <param name="Until">When a quote ends, or the day an order should have arrived.</param>
/// <param name="Difference">0.12 means 12% above recent prices.</param>
public sealed record Alert(AlertKind Kind, Guid RequestId, Guid SupplierId, DateTimeOffset? Until = null, decimal? Difference = null);

public sealed partial class PurchaseStore
{
    /// <summary>
    /// What needs a person now, worked out from the data each time. Nothing is stored, so an alert cannot outlive its reason.
    /// A fixed number of queries, however many purchases are open.
    /// </summary>
    public async Task<IReadOnlyList<Alert>> AlertsAsync(CancellationToken cancellationToken)
    {
        var now = Now;
        var (today, tomorrow) = (CairoTime.Today(now), now.AddDays(1));
        var alerts = new List<Alert>();

        var overdue = await (
            from order in db.PurchaseOrders
            join draft in db.PurchaseDrafts on order.DraftId equals draft.Id
            join quote in db.Quotes on draft.QuoteId equals quote.Id
            join rfq in db.Rfqs on quote.RfqId equals rfq.Id
            where draft.DeliveryDate < today && !db.Deliveries.Any(d => d.OrderId == order.Id)
            select new { order.RequestId, rfq.SupplierId, draft.DeliveryDate }).ToListAsync(cancellationToken);
        alerts.AddRange(overdue.Select(o => new Alert(AlertKind.DeliveryOverdue, o.RequestId, o.SupplierId, CairoTime.EndOf(o.DeliveryDate))));

        var drafts = await (
            from draft in db.PurchaseDrafts
            join quote in db.Quotes on draft.QuoteId equals quote.Id
            join rfq in db.Rfqs on quote.RfqId equals rfq.Id
            where draft.ValidUntil <= tomorrow && !db.Decisions.Any(d => d.DraftId == draft.Id)
            select new { draft.RequestId, draft.QuoteId, rfq.SupplierId, draft.ValidUntil }).ToListAsync(cancellationToken);
        alerts.AddRange(drafts.Select(d => new Alert(d.ValidUntil <= now ? AlertKind.DraftExpired : AlertKind.DraftExpiring, d.RequestId, d.SupplierId, d.ValidUntil)));

        // An old request that nobody bought would raise alerts forever, so these stop at the needed-by date.
        var open = db.MaterialRequests.Where(r => r.NeededBy >= today && !db.PurchaseOrders.Any(o => o.RequestId == r.Id));
        var materials = await open.ToDictionaryAsync(r => r.Id, r => r.MaterialId, cancellationToken);
        var rfqs = await db.Rfqs.Where(r => open.Any(o => o.Id == r.RequestId)).ToListAsync(cancellationToken);
        var messages = await db.SupplierMessages.Where(m => open.Any(o => o.Id == m.RequestId)).ToListAsync(cancellationToken);
        var quotes = await db.Quotes.Where(q => open.Any(o => o.Id == q.RequestId)).ToListAsync(cancellationToken);
        var unclear = (await db.AuditEntries.Where(a => a.Action == NeedsPerson && open.Any(o => o.Id == a.RequestId)).Select(a => a.EntityId).ToListAsync(cancellationToken)).ToHashSet();
        var prices = await PricesAsync([.. materials.Values.Distinct()], MarketStart(now), cancellationToken);
        var expiringDrafts = drafts.Select(d => d.QuoteId).ToHashSet();

        foreach (var supplier in rfqs.GroupBy(r => (r.RequestId, r.SupplierId)))
        {
            var (requestId, supplierId) = supplier.Key;
            if (Open(supplier.MaxBy(r => r.Round)!.Id, messages, quotes) is { } message)
                alerts.Add(new Alert(message.HasFile || unclear.Contains(message.Id) ? AlertKind.MessageNeedsPerson : AlertKind.MessageWaiting, requestId, supplierId));

            var current = supplier.SelectMany(r => quotes.Where(q => q.RfqId == r.Id).Select(q => (Quote: q, r.Round)))
                .OrderByDescending(x => x.Round).ThenByDescending(x => x.Quote.ReceivedAt).ThenByDescending(x => x.Quote.Id).FirstOrDefault().Quote;
            if (current is null || current.Terms.ValidUntil <= now) continue;
            if (current.Terms.ValidUntil <= tomorrow && !expiringDrafts.Contains(current.Id))
                alerts.Add(new Alert(AlertKind.QuoteExpiring, requestId, supplierId, current.Terms.ValidUntil));
            var price = prices.FirstOrDefault(p => p.RequestId == requestId && p.SupplierId == supplierId)?.Price;
            if (price is { } p && Market(prices, materials[requestId], requestId, now) is { } market && market.IsFar(p))
                alerts.Add(new Alert(AlertKind.PriceFar, requestId, supplierId, Difference: market.Difference(p)));
        }
        return [.. alerts.OrderBy(a => a.Kind).ThenBy(a => a.Until)];
    }
}

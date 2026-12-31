using Microsoft.EntityFrameworkCore;
using Mowared.Domain;

namespace Mowared.Application;

/// <summary>
/// Asks a supplier again before their price expires. It works for one contractor, changes no price and buys nothing:
/// the old quote stays until the supplier answers.
/// </summary>
public sealed class RenewalService(PurchaseStore store)
{
    public async Task<int> RenewAsync(CancellationToken cancellationToken)
    {
        var (now, tomorrow) = (store.Now, store.Now.AddDays(1));
        var candidates = await store.Db.Quotes
            .Where(q => q.Terms.ValidUntil > now && q.Terms.ValidUntil <= tomorrow && !store.Db.PurchaseOrders.Any(o => o.RequestId == q.RequestId))
            .Select(q => q.RequestId).Distinct().ToListAsync(cancellationToken);
        var sent = 0;
        foreach (var requestId in candidates) sent += await RenewAsync(requestId, cancellationToken);
        return sent;
    }

    private async Task<int> RenewAsync(Guid requestId, CancellationToken cancellationToken)
    {
        store.Db.ChangeTracker.Clear();
        await using var transaction = await store.LockAsync(requestId, cancellationToken);
        var now = store.Now;
        var request = await store.GetRequestAsync(requestId, cancellationToken);
        if (request.NeededBy < CairoTime.Today(now) || await store.Db.PurchaseOrders.AnyAsync(o => o.RequestId == requestId, cancellationToken)) return 0;

        var rfqs = await store.Db.Rfqs.Where(r => r.RequestId == requestId).ToListAsync(cancellationToken);
        var decided = await store.Db.Decisions.Where(d => d.RequestId == requestId).MaxAsync(d => (DateTimeOffset?)d.DecidedAt, cancellationToken);
        var newer = await store.NewerMessagesAsync(requestId, cancellationToken);
        var round = 1 + rfqs.Max(r => r.Round);
        var sent = 0;
        // Only current quotes that could be bought today. An incomplete one needs a person, not another request.
        foreach (var offer in (await store.RankOffersAsync(request, now, cancellationToken)).Ranked.Where(o => o.Problems.Count == 0 && o.Offer.Quote.ExpiresSoon(now)))
        {
            var rfq = rfqs.Single(r => r.Id == offer.Offer.Quote.RfqId);
            if (rfqs.Any(r => r.SupplierId == rfq.SupplierId && r.Round > rfq.Round)) continue; // asked already
            if (decided >= rfq.SentAt) continue; // the manager refused these prices
            if (newer.ContainsKey(rfq.Id)) continue; // they already wrote something new
            var supplier = await store.Db.Suppliers.SingleAsync(s => s.Id == rfq.SupplierId, cancellationToken);
            var renewal = new Rfq(request, supplier, round, now, isRenewal: true);
            store.Db.Add(renewal);
            store.Audit(Actor.System, "rfq.renewed", renewal, new { round, supplierId = supplier.Id, supplier = supplier.Name, validUntil = offer.Offer.Quote.Terms.ValidUntil }, now);
            sent++;
        }
        await store.SaveAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return sent;
    }
}

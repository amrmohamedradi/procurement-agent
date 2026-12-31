using Microsoft.EntityFrameworkCore;
using Mowared.Domain;

namespace Mowared.Application;

/// <summary>
/// Everything up to the draft. People use it now and the agent's tools will call it later, so it
/// must never contain a way to approve. That lives only in ApprovalService.
/// </summary>
public sealed class PurchasingService(PurchaseStore store)
{
    public async Task<MaterialRequest> CreateRequestAsync(User requestedBy, Guid siteId, Guid materialId,
        decimal quantity, Unit unit, DateOnly neededBy, CancellationToken cancellationToken)
    {
        var site = await store.Db.Sites.SingleOrDefaultAsync(s => s.Id == siteId, cancellationToken) ?? throw new NotFoundException("Site");
        var material = await store.Db.Materials.SingleOrDefaultAsync(m => m.Id == materialId, cancellationToken) ?? throw new NotFoundException("Material");
        var now = store.Now;
        var request = new MaterialRequest(requestedBy, site, material, quantity, unit, neededBy, now);
        store.Db.Add(request);
        store.Audit(requestedBy, "request.created", request,
            new { site = site.Name, material = material.Code, quantity, unit, neededBy }, now);
        await store.SaveAsync(cancellationToken);
        return request;
    }

    /// <summary>
    /// Sends one round to every supplier of the material. For now "sending" only records it.
    /// The caller names the round it expects, so a double click cannot send two.
    /// </summary>
    public async Task<IReadOnlyList<Rfq>> SendRfqsAsync(Actor actor, Guid requestId, int expectedRound, CancellationToken cancellationToken)
    {
        await using var transaction = await store.LockAsync(requestId, cancellationToken);
        var request = await store.GetRequestAsync(requestId, cancellationToken);
        await store.RequireNotOrderedAsync(requestId, cancellationToken);
        if (await store.FindPendingDraftAsync(requestId, cancellationToken) is not null)
            throw new ConflictException("A draft is waiting for the manager.");

        var suppliers = await store.Db.Suppliers
            .Where(s => store.Db.SupplierMaterials.Any(m => m.SupplierId == s.Id && m.MaterialId == request.MaterialId))
            .OrderBy(s => s.Name).ToListAsync(cancellationToken);
        if (suppliers.Count == 0) throw new DomainException("No supplier sells this material. Add one first.");

        var now = store.Now;
        var round = 1 + (await store.Db.Rfqs.Where(r => r.RequestId == requestId).MaxAsync(r => (int?)r.Round, cancellationToken) ?? 0);
        if (round != expectedRound) throw new ConflictException($"The next round is {round}. Reload the page.");
        var rfqs = suppliers.Select(s => new Rfq(request, s, round, now)).ToList();
        store.Db.AddRange(rfqs);
        store.Audit(actor, "rfq.sent", request, 
            new { round, rfqs = rfqs.Zip(suppliers, (r, s) => new { rfqId = r.Id, supplierId = s.Id, supplier = s.Name }) }, now);
        await store.SaveAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return rfqs;
    }

    public async Task<Quote> RecordQuoteAsync(Actor actor, Guid rfqId, QuoteTerms terms, CancellationToken cancellationToken)
    {
        var rfq = await store.Db.Rfqs.SingleOrDefaultAsync(r => r.Id == rfqId, cancellationToken) ?? throw new NotFoundException("RFQ");
        await using var transaction = await store.LockAsync(rfq.RequestId, cancellationToken);
        await store.RequireNotOrderedAsync(rfq.RequestId, cancellationToken);
        if (await store.Db.Rfqs.AnyAsync(r => r.RequestId == rfq.RequestId && r.SupplierId == rfq.SupplierId && r.Round > rfq.Round, cancellationToken))
            throw new ConflictException("This supplier has a newer round. Record the quote there.");
        var supplier = await store.Db.Suppliers.SingleAsync(s => s.Id == rfq.SupplierId, cancellationToken);

        var now = store.Now;
        var quote = new Quote(rfq, terms, now);
        store.Db.Add(quote);
        store.Audit(actor, "quote.recorded", quote, new { rfqId, supplierId = supplier.Id, supplier = supplier.Name, terms = quote.Terms }, now);
        await store.SaveAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return quote;
    }

    /// <summary>Prepares a purchase for the manager. This is the last step the agent will ever have.</summary>
    public async Task<PurchaseDraft> DraftAsync(Actor actor, Guid requestId, Guid quoteId, CancellationToken cancellationToken)
    {
        await using var transaction = await store.LockAsync(requestId, cancellationToken);
        var request = await store.GetRequestAsync(requestId, cancellationToken);
        await store.RequireNotOrderedAsync(requestId, cancellationToken);
        if (await store.FindPendingDraftAsync(requestId, cancellationToken) is not null)
            throw new ConflictException("A draft is already waiting for the manager.");

        var now = store.Now;
        var offers = await store.RankOffersAsync(request, now, cancellationToken);
        var position = offers.Ranked.ToList().FindIndex(o => o.Offer.Quote.Id == quoteId);
        if (position < 0)
        {
            if (await store.Db.Quotes.AnyAsync(q => q.Id == quoteId && q.RequestId == requestId, cancellationToken))
                throw new ConflictException("The supplier has sent a newer quote.");
            throw new NotFoundException("Quote");
        }

        var chosen = offers.Ranked[position];
        var draft = new PurchaseDraft(offers.Contractor, request, chosen.Offer.Quote, now);
        store.Db.Add(draft);
        store.Audit(actor, "draft.created", draft,
            new { quoteId, supplierId = chosen.Offer.SupplierId, draft.Total, rank = position + 1, score = chosen.Score }, now);
        await store.SaveAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return draft;
    }

    public async Task<Delivery> RecordDeliveryAsync(User recordedBy, Guid requestId, DateOnly deliveredOn, CancellationToken cancellationToken)
    {
        var order = await store.Db.PurchaseOrders.SingleOrDefaultAsync(o => o.RequestId == requestId, cancellationToken)
            ?? throw new NotFoundException("Order");
        var now = store.Now;
        var delivery = new Delivery(order, recordedBy, deliveredOn, now);
        store.Db.Add(delivery);
        store.Audit(recordedBy, "delivery.recorded", delivery, new { deliveredOn }, now);
        await store.SaveAsync(cancellationToken, "This delivery was already recorded.");
        return delivery;
    }
}

using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Mowared.Application.Reading;
using Mowared.Domain;

namespace Mowared.Application;

/// <summary>
/// Everything up to the draft, for people and for the agent's tools, so it must never contain a way to approve.
/// That lives only in ApprovalService. The agent gets extra limits here, checked under the lock.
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
        if (actor.Type == ActorType.Agent && !(await store.ProgressAsync(request, store.Now, cancellationToken)).CanSend)
            throw new ConflictException("Suppliers have already been asked. Only the manager can ask for another round.");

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

    /// <summary>Keeps what the supplier wrote. Pasting the same text twice changes nothing.</summary>
    public async Task<SupplierMessage> RecordMessageAsync(Actor actor, Guid rfqId, string text, CancellationToken cancellationToken)
    {
        var rfq = await store.Db.Rfqs.SingleOrDefaultAsync(r => r.Id == rfqId, cancellationToken) ?? throw new NotFoundException("RFQ");
        await using var transaction = await store.LockAsync(rfq.RequestId, cancellationToken);
        await RequireOpenAsync(rfq, cancellationToken);
        var now = store.Now;
        var message = new SupplierMessage(rfq, text, now);
        var last = await store.Db.SupplierMessages.Where(m => m.RfqId == rfqId).OrderByDescending(m => m.ReceivedAt).ThenByDescending(m => m.Id).FirstOrDefaultAsync(cancellationToken);
        if (last is { HasFile: false } && last.Text == message.Text) return last;
        store.Db.Add(message);
        store.Audit(actor, "message.received", message, new { supplier = await store.SupplierNameAsync(rfqId, cancellationToken), text = message.Text }, now);
        await store.SaveAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return message;
    }

    /// <summary>The newest message, if it is this very file and its text was read. Then it is not paid for twice.</summary>
    public async Task<SupplierMessage?> FindSameFileAsync(Guid rfqId, byte[] content, CancellationToken cancellationToken)
    {
        await RequireOpenAsync(await store.Db.Rfqs.SingleOrDefaultAsync(r => r.Id == rfqId, cancellationToken) ?? throw new NotFoundException("RFQ"), cancellationToken);
        var last = await store.Db.SupplierMessages.Where(m => m.RfqId == rfqId).OrderByDescending(m => m.ReceivedAt).ThenByDescending(m => m.Id).FirstOrDefaultAsync(cancellationToken);
        return last is { HasFile: true, Text: not "" } && await store.Db.MessageFiles.AnyAsync(f => f.MessageId == last.Id && f.Content == content, cancellationToken) ? last : null;
    }

    /// <summary>Keeps the supplier's file, together with its text if a model could copy it.</summary>
    public async Task<SupplierMessage> RecordFileAsync(User user, Guid rfqId, string? name, byte[] content, string text, CancellationToken cancellationToken)
    {
        var rfq = await store.Db.Rfqs.SingleOrDefaultAsync(r => r.Id == rfqId, cancellationToken) ?? throw new NotFoundException("RFQ");
        await using var transaction = await store.LockAsync(rfq.RequestId, cancellationToken);
        await RequireOpenAsync(rfq, cancellationToken);
        var now = store.Now;
        var message = new SupplierMessage(rfq, text, now, hasFile: true);
        var file = new MessageFile(message, name, content);
        store.Db.AddRange(message, file);
        store.Audit(user, "message.received", message, new
        {
            supplier = await store.SupplierNameAsync(rfqId, cancellationToken), text = message.Text,
            file = new { file.Name, file.ContentType, bytes = content.Length, sha256 = Convert.ToHexStringLower(SHA256.HashData(content)) },
        }, now);
        await store.SaveAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return message;
    }

    /// <summary>
    /// The agent's only way to save a quote. In one step it writes down what was read and what happened to the message:
    /// a clear quote is saved, anything else goes to a person. Returns null if a person has to look.
    /// </summary>
    /// <param name="reading">Null when the model answered but its answer was unusable.</param>
    public async Task<Quote?> SettleAsync(Guid messageId, QuoteReading? reading, CancellationToken cancellationToken)
    {
        var message = await store.Db.SupplierMessages.SingleOrDefaultAsync(m => m.Id == messageId, cancellationToken) ?? throw new NotFoundException("Message");
        var rfq = await store.Db.Rfqs.SingleAsync(r => r.Id == message.RfqId, cancellationToken);
        await using var transaction = await store.LockAsync(rfq.RequestId, cancellationToken);
        var supplier = await store.SupplierNameAsync(rfq.Id, cancellationToken);
        var now = store.Now;
        if (reading is not null) store.AuditReading(Actor.Agent, message, supplier, reading, now);

        // A person or another run may have finished it, or a newer message arrived, while the model was reading.
        var request = await store.GetRequestAsync(rfq.RequestId, cancellationToken);
        if (await store.Db.PurchaseOrders.AnyAsync(o => o.RequestId == request.Id, cancellationToken)
            || (await store.ProgressAsync(request, now, cancellationToken)).Waiting.All(s => s.Message!.Id != messageId))
        {
            await store.SaveAsync(cancellationToken); // the reading still cost something
            await transaction.CommitAsync(cancellationToken);
            throw new ConflictException("This message is not waiting to be read.");
        }

        Quote? quote = null;
        if (reading is { Unclear.Count: 0 })
            try { quote = new Quote(rfq, reading.Terms, now, message, ActorType.Agent); }
            catch (DomainException) { } // clear to read, but not a quote we can store
        if (quote is not null) AddQuote(Actor.Agent, quote, rfq, supplier, now);
        else store.Audit(Actor.Agent, PurchaseStore.NeedsPerson, message, new { supplier, fields = reading?.Unclear ?? [] }, now);
        await store.SaveAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return quote;
    }

    private void AddQuote(Actor actor, Quote quote, Rfq rfq, string supplier, DateTimeOffset now)
    {
        store.Db.Add(quote);
        store.Audit(actor, "quote.recorded", quote, new { rfqId = rfq.Id, messageId = quote.MessageId, supplierId = rfq.SupplierId, supplier, terms = quote.Terms }, now);
    }

    private async Task RequireOpenAsync(Rfq rfq, CancellationToken cancellationToken)
    {
        await store.RequireNotOrderedAsync(rfq.RequestId, cancellationToken);
        if (await store.Db.Rfqs.AnyAsync(r => r.RequestId == rfq.RequestId && r.SupplierId == rfq.SupplierId && r.Round > rfq.Round, cancellationToken))
            throw new ConflictException("This supplier has a newer round. Record the quote there.");
    }

    /// <summary>A quote that a person typed or checked. The agent uses SettleAsync.</summary>
    public async Task<Quote> RecordQuoteAsync(User user, Guid rfqId, QuoteTerms terms, Guid? messageId, CancellationToken cancellationToken)
    {
        var rfq = await store.Db.Rfqs.SingleOrDefaultAsync(r => r.Id == rfqId, cancellationToken) ?? throw new NotFoundException("RFQ");
        await using var transaction = await store.LockAsync(rfq.RequestId, cancellationToken);
        await RequireOpenAsync(rfq, cancellationToken);
        var message = messageId is null ? null
            : await store.Db.SupplierMessages.SingleOrDefaultAsync(m => m.Id == messageId && m.RfqId == rfqId, cancellationToken) ?? throw new NotFoundException("Message");
        // Without this, a quote typed from memory would cover a message that nobody has read.
        if (message is null && (await store.NewerMessagesAsync(rfq.RequestId, cancellationToken)).ContainsKey(rfqId))
            throw new ConflictException("A message from this supplier has not been read yet. Open the form again to see it.");

        var now = store.Now;
        var quote = new Quote(rfq, terms, now, message);
        AddQuote(user, quote, rfq, await store.SupplierNameAsync(rfqId, cancellationToken), now);
        await store.SaveAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return quote;
    }

    /// <summary>Prepares a purchase for the manager. This is the last step the agent has, and only for the best quote.</summary>
    public async Task<PurchaseDraft> DraftAsync(Actor actor, Guid requestId, Guid quoteId, CancellationToken cancellationToken)
    {
        await using var transaction = await store.LockAsync(requestId, cancellationToken);
        var request = await store.GetRequestAsync(requestId, cancellationToken);
        await store.RequireNotOrderedAsync(requestId, cancellationToken);
        if (await store.FindPendingDraftAsync(requestId, cancellationToken) is not null)
            throw new ConflictException("A draft is already waiting for the manager.");

        var now = store.Now;
        if (actor.Type == ActorType.Agent)
        {
            var progress = await store.ProgressAsync(request, now, cancellationToken);
            if (progress.DraftableQuoteId is null) throw new ConflictException(progress.WhyNoDraft!);
            if (progress.DraftableQuoteId != quoteId) throw new ConflictException("Only the recommended quote can be drafted.");
        }
        var offers = await store.RankOffersAsync(request, now, cancellationToken);
        var position = offers.Ranked.ToList().FindIndex(o => o.Offer.Quote.Id == quoteId);
        if (position < 0)
        {
            if (await store.Db.Quotes.AnyAsync(q => q.Id == quoteId && q.RequestId == requestId, cancellationToken))
                throw new ConflictException("The supplier has sent a newer quote.");
            throw new NotFoundException("Quote");
        }

        if (actor.Type == ActorType.Agent && position != 0) throw new ConflictException("Only the recommended quote can be drafted.");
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

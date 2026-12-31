using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Mowared.Domain;

namespace Mowared.Application;

public enum ReplyState { NoReply, Waiting, NeedsPerson, Quoted }

/// <summary>Where one supplier stands: their newest RFQ and their newest message to it.</summary>
public sealed record SupplierProgress(string Supplier, Guid RfqId, int Round, SupplierMessage? Message, ReplyState State, IReadOnlyList<string> Unclear);

/// <summary>
/// What may happen next to a purchase without a person. The agent works from this, and PurchasingService checks it
/// again under the lock, so a wrong idea from the model changes nothing.
/// </summary>
public sealed record PurchaseProgress(IReadOnlyList<SupplierProgress> Suppliers, int NextRound, bool CanSend, bool DraftPending, Guid? DraftableQuoteId, string? WhyNoDraft, bool PriceIsFar)
{
    public IEnumerable<SupplierProgress> Waiting => Suppliers.Where(s => s.State == ReplyState.Waiting);
    public bool HasWork => !DraftPending && (CanSend || DraftableQuoteId is not null || Waiting.Any());
}

public sealed partial class PurchaseStore
{
    public const string NeedsPerson = "quote.needs_person";

    /// <summary>
    /// The newest message to one RFQ, if no quote covers it yet. A quote covers the message it was made from.
    /// One typed by hand covers every message before it.
    /// </summary>
    private static SupplierMessage? Open(Guid rfqId, IEnumerable<SupplierMessage> messages, IEnumerable<Quote> quotes)
    {
        var message = messages.Where(m => m.RfqId == rfqId).OrderBy(m => m.ReceivedAt).ThenBy(m => m.Id).LastOrDefault();
        var quote = quotes.Where(q => q.RfqId == rfqId).OrderBy(q => q.ReceivedAt).ThenBy(q => q.Id).LastOrDefault();
        var covered = message is null || (quote is not null && (quote.MessageId is { } source ? source == message.Id : quote.ReceivedAt >= message.ReceivedAt));
        return covered ? null : message;
    }

    /// <summary>What suppliers wrote after their prices, by the RFQ of the price. Such a price may be out of date.</summary>
    public async Task<IReadOnlyDictionary<Guid, SupplierMessage>> NewerMessagesAsync(Guid requestId, CancellationToken cancellationToken)
    {
        var rfqs = await db.Rfqs.Where(r => r.RequestId == requestId).ToListAsync(cancellationToken);
        var messages = await db.SupplierMessages.Where(m => m.RequestId == requestId).ToListAsync(cancellationToken);
        var quotes = await db.Quotes.Where(q => q.RequestId == requestId).ToListAsync(cancellationToken);
        var newer = new Dictionary<Guid, SupplierMessage>();
        foreach (var rfq in rfqs)
            if (rfqs.Where(r => r.SupplierId == rfq.SupplierId && r.Round >= rfq.Round).OrderByDescending(r => r.Round)
                    .Select(r => Open(r.Id, messages, quotes)).FirstOrDefault(m => m is not null) is { } message)
                newer[rfq.Id] = message;
        return newer;
    }

    public async Task<PurchaseProgress> ProgressAsync(MaterialRequest request, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var id = request.Id;
        var rfqs = await (from r in db.Rfqs where r.RequestId == id join s in db.Suppliers on r.SupplierId equals s.Id select new { Rfq = r, s.Name }).ToListAsync(cancellationToken);
        var messages = await db.SupplierMessages.Where(m => m.RequestId == id).ToListAsync(cancellationToken);
        var quotes = await db.Quotes.Where(q => q.RequestId == id).ToListAsync(cancellationToken);
        var unclear = (await db.AuditEntries.Where(a => a.RequestId == id && a.Action == NeedsPerson).ToListAsync(cancellationToken))
            .GroupBy(a => a.EntityId).ToDictionary(g => g.Key, g => Fields(g.First().DataJson));

        var suppliers = rfqs.GroupBy(r => r.Rfq.SupplierId).Select(g => g.MaxBy(r => r.Rfq.Round)!).OrderBy(r => r.Name).Select(r =>
        {
            var message = messages.Where(m => m.RfqId == r.Rfq.Id).OrderBy(m => m.ReceivedAt).ThenBy(m => m.Id).LastOrDefault();
            // Code cannot check a copied picture, so the agent never reads one.
            var state = Open(r.Rfq.Id, messages, quotes) is not null ? message!.HasFile || unclear.ContainsKey(message.Id) ? ReplyState.NeedsPerson : ReplyState.Waiting
                : quotes.All(q => q.RfqId != r.Rfq.Id) ? ReplyState.NoReply : ReplyState.Quoted;
            return new SupplierProgress(r.Name, r.Rfq.Id, r.Rfq.Round, message, state, state == ReplyState.NeedsPerson ? unclear.GetValueOrDefault(message!.Id) ?? [] : []);
        }).ToList();

        var ordered = await db.PurchaseOrders.AnyAsync(o => o.RequestId == id, cancellationToken);
        var pending = await FindPendingDraftAsync(id, cancellationToken) is not null;
        var last = await db.Decisions.Where(d => d.RequestId == id).OrderByDescending(d => d.DecidedAt).FirstOrDefaultAsync(cancellationToken);
        // A renewal asks one supplier. Only a full round counts as having asked everyone.
        var round = rfqs.Where(r => !r.Rfq.IsRenewal).Select(r => r.Rfq.Round).DefaultIfEmpty(0).Max();
        var priceIsFar = false;
        // The agent asks once, and again only when the manager wants new quotes. It cannot flood suppliers.
        var mayAsk = round == 0 || (last?.Kind == DecisionKind.AnotherRound && rfqs.All(r => r.Rfq.IsRenewal || r.Rfq.SentAt < last.DecidedAt));
        var canSend = !ordered && !pending && mayAsk
            && await db.SupplierMaterials.AnyAsync(m => m.MaterialId == request.MaterialId, cancellationToken);

        async Task<(Guid? Quote, string? Why)> Draftable()
        {
            if (ordered) return (null, "This request has already been ordered.");
            if (pending) return (null, "A draft is already waiting for the manager.");
            if (last?.Kind == DecisionKind.Rejected) return (null, "The manager rejected the last draft. A person decides what happens next.");
            if (round == 0 || (last?.Kind == DecisionKind.AnotherRound && mayAsk)) return (null, "Suppliers have not been asked yet.");
            if (suppliers.Any(s => s.State == ReplyState.Waiting)) return (null, "A supplier's message has not been read yet.");
            if (suppliers.Any(s => s.State == ReplyState.NeedsPerson)) return (null, "A person has to check a supplier's message first.");
            var ranked = (await RankOffersAsync(request, now, cancellationToken)).Ranked;
            var newer = await NewerMessagesAsync(id, cancellationToken);
            if (ranked.Any(o => newer.ContainsKey(o.Offer.Quote.RfqId))) return (null, "A supplier wrote again about an older quote. A new quote from them, or a person, has to settle it.");
            var newest = rfqs.Where(r => r.Rfq.Round >= round).Select(r => r.Rfq.Id).ToHashSet();
            var comparable = ranked.Count(o => o.Score is not null && newest.Contains(o.Offer.Quote.RfqId));
            if (comparable < 2 && suppliers.Any(s => s.State == ReplyState.NoReply)) return (null, "Fewer than two quotes can be compared, and not every supplier has answered.");
            if (ranked.Count == 0 || ranked[0].Score is null) return (null, "No quote can be compared.");
            var best = ranked[0].Offer.Quote.Id;
            if (await db.PurchaseDrafts.AnyAsync(d => d.QuoteId == best, cancellationToken)) return (null, "The manager has already seen the best quote.");
            var unit = await db.Materials.Where(m => m.Id == request.MaterialId).Select(m => m.DefaultUnit).SingleAsync(cancellationToken);
            var vatRate = await db.Contractors.Select(c => c.VatRate).SingleAsync(cancellationToken);
            if (ranked[0].Offer.Quote.PriceBeforeVat(unit, vatRate) is { } price && await MarketAsync(request, now, cancellationToken) is { } market && market.IsFar(price))
            {
                priceIsFar = true;
                return (null, "The best price is far from recent prices. A person has to check it.");
            }
            return (best, null);
        }
        var (quoteId, why) = await Draftable();
        return new PurchaseProgress(suppliers, 1 + rfqs.Select(r => r.Rfq.Round).DefaultIfEmpty(0).Max(), canSend, pending, quoteId, why, priceIsFar);
    }

    private static List<string> Fields(string json) =>
        [.. JsonDocument.Parse(json).RootElement.GetProperty("fields").EnumerateArray().Select(f => f.GetString()!)];
}

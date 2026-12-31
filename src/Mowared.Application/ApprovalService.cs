using Microsoft.EntityFrameworkCore;
using Mowared.Domain;

namespace Mowared.Application;

public sealed record DecisionResult(Decision Decision, PurchaseOrder? Order);

/// <summary>
/// The only code that approves a purchase. It takes a User, not an Actor, so the agent has nothing
/// to pass. Never register this class as an agent tool or inject it into agent code.
/// </summary>
public sealed class ApprovalService(PurchaseStore store)
{
    public async Task<DecisionResult> DecideAsync(User manager, Guid draftId, DecisionKind kind, string? note, CancellationToken cancellationToken)
    {
        var draft = await store.Db.PurchaseDrafts.SingleOrDefaultAsync(d => d.Id == draftId, cancellationToken)
            ?? throw new NotFoundException("Draft");
        await using var transaction = await store.LockAsync(draft.RequestId, cancellationToken);
        if (await store.Db.Decisions.AnyAsync(d => d.DraftId == draftId, cancellationToken))
            throw new ConflictException("This draft was already decided.");

        var now = store.Now;
        if (kind == DecisionKind.Approved)
        {
            var request = await store.GetRequestAsync(draft.RequestId, cancellationToken);
            var offers = await store.RankOffersAsync(request, now, cancellationToken);
            var offer = offers.Ranked.SingleOrDefault(o => o.Offer.Quote.Id == draft.QuoteId)
                ?? throw new ConflictException("The supplier has sent a newer quote since this draft. Ask for another round or reject it.");
            if ((await store.NewerMessagesAsync(request.Id, cancellationToken)).ContainsKey(offer.Offer.Quote.RfqId))
                throw new ConflictException("The supplier has written again since this quote. Read that message first, then reject this draft or ask for another round.");
            if (offer.Problems.Count > 0)
                throw new DomainException($"This quote can no longer be purchased: {string.Join(", ", offer.Problems)}.");
        }

        var decision = new Decision(draft, manager, kind, note, now);
        var order = kind == DecisionKind.Approved ? new PurchaseOrder(decision, now) : null;
        store.Db.Add(decision);
        if (order is not null) store.Db.Add(order);
        store.Audit(manager, "draft.decided", decision, new { draftId, kind, note, draft.Total, orderId = order?.Id }, now);
        await store.SaveAsync(cancellationToken, "This draft was already decided.",
            blocked: "Your account or the quote changed before the decision was saved.");
        await transaction.CommitAsync(cancellationToken);
        return new DecisionResult(decision, order);
    }
}

namespace Mowared.Domain;

// The approval rule, in order: PurchaseDraft -> Decision (by a manager) -> PurchaseOrder.
// All three are written once and never changed; the database rejects updates and deletes.

/// <summary>
/// A purchase prepared for a manager. This is the furthest the agent can go.
/// Price and terms are copied from the quote, so what was approved cannot change later.
/// </summary>
public sealed class PurchaseDraft : TenantEntity, IPartOfRequest
{
    public Guid RequestId { get; private set; }
    public Guid QuoteId { get; private set; }
    public decimal Quantity { get; private set; }
    public Unit Unit { get; private set; }
    public decimal GoodsBeforeVat { get; private set; }
    public decimal Vat { get; private set; }
    public decimal Delivery { get; private set; }
    public decimal Total { get; private set; }
    public DateOnly DeliveryDate { get; private set; }
    public string PaymentTerms { get; private set; } = null!;
    public DateTimeOffset ValidUntil { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    private PurchaseDraft() { }

    public PurchaseDraft(Contractor contractor, MaterialRequest request, Quote quote, DateTimeOffset now)
        : base(contractor.Id)
    {
        if (request.ContractorId != contractor.Id || quote.ContractorId != contractor.Id)
            throw new DomainException("Request and quote must belong to the same contractor.");
        if (quote.RequestId != request.Id)
            throw new DomainException("The quote answers a different request.");

        var problems = quote.FindProblems(request, contractor.VatRate, now);
        if (problems.Count > 0)
            throw new DomainException($"This quote cannot be purchased: {string.Join(", ", problems)}.");
        var cost = quote.CostFor(request, contractor.VatRate);

        RequestId = request.Id;
        QuoteId = quote.Id;
        Quantity = request.Quantity;
        Unit = request.Unit;
        GoodsBeforeVat = cost.GoodsBeforeVat;
        Vat = cost.Vat;
        Delivery = cost.Delivery;
        Total = cost.Total;
        DeliveryDate = quote.Terms.DeliveryDate!.Value;
        PaymentTerms = quote.Terms.PaymentTerms!.Trim();
        ValidUntil = quote.Terms.ValidUntil!.Value;
        CreatedAt = now;
    }
}

public enum DecisionKind { Approved, Rejected, AnotherRound }

/// <summary>A manager's recorded choice. Creating one requires a User, which the agent never has.</summary>
public sealed class Decision : TenantEntity, IPartOfRequest
{
    public Guid RequestId { get; private set; }
    public Guid DraftId { get; private set; }
    public Guid DecidedByUserId { get; private set; }
    public DecisionKind Kind { get; private set; }
    public string? Note { get; private set; }
    public DateTimeOffset DecidedAt { get; private set; }

    private Decision() { }

    public Decision(PurchaseDraft draft, User decidedBy, DecisionKind kind, string? note, DateTimeOffset now)
        : base(draft.ContractorId)
    {
        if (decidedBy.ContractorId != ContractorId)
            throw new DomainException("The manager belongs to a different contractor.");
        if (decidedBy.Role != UserRole.Manager || !decidedBy.IsActive)
            throw new DomainException("Only an active manager can decide on a purchase.");
        if (kind == DecisionKind.Approved && draft.ValidUntil <= now)
            throw new DomainException("The quote expired. Ask for another round.");

        RequestId = draft.RequestId;
        DraftId = draft.Id;
        DecidedByUserId = decidedBy.Id;
        Kind = Defined(kind, "Decision");
        Note = Storable(note, "Note");
        DecidedAt = now;
    }
}

/// <summary>Exists only because of an approval. There is no other way to construct one.</summary>
public sealed class PurchaseOrder : TenantEntity, IPartOfRequest
{
    public Guid RequestId { get; private set; }
    public Guid DraftId { get; private set; }
    public Guid DecisionId { get; private set; }
    /// <summary>Always Approved. Part of the foreign key, so the database checks it too.</summary>
    public DecisionKind DecisionKind { get; private set; }
    public DateTimeOffset IssuedAt { get; private set; }

    private PurchaseOrder() { }

    public PurchaseOrder(Decision decision, DateTimeOffset now) : base(decision.ContractorId)
    {
        if (decision.Kind != DecisionKind.Approved)
            throw new DomainException("A purchase order needs an approval.");
        RequestId = decision.RequestId;
        DraftId = decision.DraftId;
        DecisionId = decision.Id;
        DecisionKind = decision.Kind;
        IssuedAt = now;
    }
}

/// <summary>When the goods really arrived. Compared with the promised date, this becomes the supplier's record.</summary>
public sealed class Delivery : TenantEntity, IPartOfRequest
{
    public Guid RequestId { get; private set; }
    public Guid OrderId { get; private set; }
    public Guid RecordedByUserId { get; private set; }
    public DateOnly DeliveredOn { get; private set; }
    public DateTimeOffset RecordedAt { get; private set; }

    private Delivery() { }

    public Delivery(PurchaseOrder order, User recordedBy, DateOnly deliveredOn, DateTimeOffset now) : base(order.ContractorId)
    {
        if (recordedBy.ContractorId != ContractorId)
            throw new DomainException("The order belongs to a different contractor.");
        if (deliveredOn > CairoTime.Today(now)) throw new DomainException("A delivery cannot be recorded before it happens.");
        if (deliveredOn < CairoTime.Today(order.IssuedAt)) throw new DomainException("A delivery cannot be earlier than its order.");
        RequestId = order.RequestId;
        OrderId = order.Id;
        RecordedByUserId = recordedBy.Id;
        DeliveredOn = deliveredOn;
        RecordedAt = now;
    }
}

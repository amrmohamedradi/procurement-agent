namespace Mowared.Domain;

/// <summary>What a site needs: "40 tonnes of 16mm rebar, at this site, by this date".</summary>
public sealed class MaterialRequest : TenantEntity
{
    public Guid SiteId { get; private set; }
    public Guid MaterialId { get; private set; }
    public Guid RequestedByUserId { get; private set; }
    public decimal Quantity { get; private set; }
    public Unit Unit { get; private set; }
    public DateOnly NeededBy { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }

    private MaterialRequest() { }

    public MaterialRequest(User requestedBy, Site site, Material material, decimal quantity, Unit unit,
        DateOnly neededBy, DateTimeOffset now) : base(requestedBy.ContractorId)
    {
        if (site.ContractorId != ContractorId || material.ContractorId != ContractorId)
            throw new DomainException("Site and material must belong to the requester's contractor.");
        if (quantity <= 0) throw new DomainException("Quantity must be positive.");
        Storable(quantity, "Quantity");
        Units.Convert(quantity, unit, material.DefaultUnit); // rejects e.g. rebar in cubic metres
        RequestedByUserId = requestedBy.Id;
        SiteId = site.Id;
        MaterialId = material.Id;
        Quantity = quantity;
        Unit = unit;
        NeededBy = neededBy;
        CreatedAt = now;
    }
}

/// <summary>One request for quote, sent to one supplier. "Another round" adds rows with a higher Round.</summary>
public sealed class Rfq : TenantEntity
{
    public Guid RequestId { get; private set; }
    public Guid SupplierId { get; private set; }
    public int Round { get; private set; }
    public DateTimeOffset SentAt { get; private set; }

    private Rfq() { }

    public Rfq(MaterialRequest request, Supplier supplier, int round, DateTimeOffset now) : base(request.ContractorId)
    {
        if (supplier.ContractorId != ContractorId)
            throw new DomainException("Supplier belongs to a different contractor.");
        if (round < 1) throw new DomainException("Round starts at 1.");
        RequestId = request.Id;
        SupplierId = supplier.Id;
        Round = round;
        SentAt = now;
    }
}

/// <summary>Terms as the supplier stated them. Null means "not stated": never replace it with a guess.</summary>
public sealed record QuoteTerms(
    decimal? UnitPrice,
    string? Currency,
    Unit? PriceUnit,
    bool? PriceIncludesVat,
    decimal? Quantity,
    Unit? QuantityUnit,
    decimal? DeliveryCost,
    DateOnly? DeliveryDate,
    DateTimeOffset? ValidUntil,
    string? PaymentTerms);

public sealed class Quote : TenantEntity
{
    public Guid RequestId { get; private set; }
    public Guid RfqId { get; private set; }
    public QuoteTerms Terms { get; private set; } = null!;
    public DateTimeOffset ReceivedAt { get; private set; }

    private Quote() { }

    public Quote(Rfq rfq, QuoteTerms terms, DateTimeOffset now) : base(rfq.ContractorId)
    {
        Storable(terms.UnitPrice, "Unit price");
        Storable(terms.Quantity, "Quantity");
        Storable(terms.DeliveryCost, "Delivery cost");
        Storable(terms.PaymentTerms, "Payment terms");
        if (terms.Currency is { } currency && (currency.Length != 3 || !currency.All(char.IsAsciiLetterUpper)))
            throw new DomainException("Currency must be a 3-letter code such as EGP.");
        RequestId = rfq.RequestId;
        RfqId = rfq.Id;
        Terms = terms;
        ReceivedAt = now;
    }
}

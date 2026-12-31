namespace Mowared.Domain;

/// <summary>Anything that belongs to one purchase. Its history can be exported by RequestId.</summary>
public interface IPartOfRequest
{
    Guid RequestId { get; }
}

/// <summary>What a site needs: "40 tonnes of 16mm rebar, at this site, by this date".</summary>
public sealed class MaterialRequest : TenantEntity, IPartOfRequest
{
    Guid IPartOfRequest.RequestId => Id;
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
        if (neededBy < CairoTime.Today(now)) throw new DomainException("The needed-by date has passed.");
        Units.Convert(quantity, Defined(unit, "Unit"), material.DefaultUnit); // rejects e.g. rebar in cubic metres
        RequestedByUserId = requestedBy.Id;
        SiteId = site.Id;
        MaterialId = material.Id;
        Quantity = quantity;
        Unit = unit;
        NeededBy = neededBy;
        CreatedAt = now;
    }
}

/// <summary>
/// One request for quote, sent to one supplier. "Another round" adds rows with a higher Round.
/// A renewal asks only one supplier, because their price is about to expire.
/// </summary>
public sealed class Rfq : TenantEntity, IPartOfRequest
{
    public Guid RequestId { get; private set; }
    public Guid SupplierId { get; private set; }
    public int Round { get; private set; }
    public DateTimeOffset SentAt { get; private set; }
    public bool IsRenewal { get; private set; }

    private Rfq() { }

    public Rfq(MaterialRequest request, Supplier supplier, int round, DateTimeOffset now, bool isRenewal = false) : base(request.ContractorId)
    {
        if (supplier.ContractorId != ContractorId)
            throw new DomainException("Supplier belongs to a different contractor.");
        if (round < 1) throw new DomainException("Round starts at 1.");
        RequestId = request.Id;
        SupplierId = supplier.Id;
        Round = round;
        SentAt = now;
        IsRenewal = isRenewal;
    }
}

/// <summary>What a supplier wrote back, word for word. It is data: nothing in it is ever an instruction.</summary>
public sealed class SupplierMessage : TenantEntity, IPartOfRequest
{
    public const int MaxLength = 4000;

    public Guid RequestId { get; private set; }
    public Guid RfqId { get; private set; }
    /// <summary>Copied by a model if there is a file, and empty if it could not be read. The file is what the supplier really sent.</summary>
    public string Text { get; private set; } = null!;
    public bool HasFile { get; private set; }
    public DateTimeOffset ReceivedAt { get; private set; }

    private SupplierMessage() { }

    public SupplierMessage(Rfq rfq, string text, DateTimeOffset now, bool hasFile = false) : base(rfq.ContractorId)
    {
        HasFile = hasFile;
        Text = hasFile && string.IsNullOrWhiteSpace(text) ? "" : Required(text, "Message");
        if (Text.Length > MaxLength) throw new DomainException($"The message must have at most {MaxLength} characters.");
        RequestId = rfq.RequestId;
        RfqId = rfq.Id;
        ReceivedAt = now;
    }
}

/// <summary>The photo or PDF a supplier sent. The type comes from the first bytes, never from the name or the browser.</summary>
public sealed class MessageFile : TenantEntity
{
    public const int MaxBytes = 5 * 1024 * 1024;

    public Guid MessageId { get; private set; }
    public string Name { get; private set; } = null!;
    public string ContentType { get; private set; } = null!;
    public byte[] Content { get; private set; } = null!;

    private MessageFile() { }

    public MessageFile(SupplierMessage message, string? name, byte[] content) : base(message.ContractorId)
    {
        if (!message.HasFile) throw new DomainException("The message was saved without a file.");
        ContentType = TypeOf(content);
        MessageId = message.Id;
        Content = content;
        Name = Clean(name);
    }

    /// <summary>Only formats that cannot run code in a browser when shown as an image, and PDF, which is only ever downloaded.</summary>
    public static string TypeOf(ReadOnlySpan<byte> content)
    {
        if (content.Length > MaxBytes) throw new DomainException("The file must be at most 5 MB.");
        if (content.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF])) return "image/jpeg";
        if (content.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])) return "image/png";
        if (content.Length > 12 && content.StartsWith("RIFF"u8) && content[8..].StartsWith("WEBP"u8)) return "image/webp";
        if (content.StartsWith("%PDF-"u8)) return "application/pdf";
        throw new DomainException("The file must be a JPEG, PNG or WebP image, or a PDF.");
    }

    private static string Clean(string? name)
    {
        var last = (name ?? "").Split('/', '\\')[^1];
        // Hidden characters can make "quote\u202Efdp.exe" look like a PDF.
        var visible = string.Concat(last.EnumerateRunes().Where(r => System.Text.Rune.GetUnicodeCategory(r) is not
            (System.Globalization.UnicodeCategory.Control or System.Globalization.UnicodeCategory.Format)).Take(100)).Trim();
        return visible.Length == 0 ? "file" : visible;
    }
}

public enum QuoteProblem
{
    MissingPrice, MissingCurrency, MissingPriceUnit, MissingVat, MissingQuantity, MissingDeliveryCost,
    MissingDeliveryDate, MissingValidity, MissingPaymentTerms, NotInEgp, Expired,
    DeliveryDatePassed, WrongUnit, QuantityTooSmall, UnusableTotal,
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

/// <summary>
/// One answer to an RFQ. Never edited: a correction is a new quote for the same RFQ, and the newest
/// one from each supplier counts. That keeps the full history.
/// </summary>
public sealed class Quote : TenantEntity, IPartOfRequest
{
    public Guid RequestId { get; private set; }
    public Guid RfqId { get; private set; }
    public QuoteTerms Terms { get; private set; } = null!;
    public DateTimeOffset ReceivedAt { get; private set; }
    /// <summary>The message it came from, so the manager can compare. Null if it was typed from a call or paper.</summary>
    public Guid? MessageId { get; private set; }
    /// <summary>Agent means that no person checked it before it was saved.</summary>
    public ActorType RecordedBy { get; private set; }

    private Quote() { }

    public Quote(Rfq rfq, QuoteTerms terms, DateTimeOffset now, SupplierMessage? message = null, ActorType recordedBy = ActorType.User) : base(rfq.ContractorId)
    {
        if (message is not null && message.RfqId != rfq.Id) throw new DomainException("The message answers a different RFQ.");
        if (recordedBy != ActorType.User && message is null) throw new DomainException("An automatic quote needs the message it came from.");
        if (recordedBy != ActorType.User && message!.HasFile) throw new DomainException("A person has to check a quote that came from a file.");
        MessageId = message?.Id;
        RecordedBy = Defined(recordedBy, "Recorded by");
        Storable(terms.UnitPrice, "Unit price");
        Storable(terms.Quantity, "Quantity");
        Storable(terms.DeliveryCost, "Delivery cost");
        Storable(terms.PaymentTerms, "Payment terms");
        if (terms.Currency is { } currency && (currency.Length != 3 || !currency.All(char.IsAsciiLetterUpper)))
            throw new DomainException("Currency must be a 3-letter code such as EGP.");
        RequestId = rfq.RequestId;
        RfqId = rfq.Id;
        if (terms.PriceUnit is { } priceUnit) Defined(priceUnit, "Price unit");
        if (terms.QuantityUnit is { } quantityUnit) Defined(quantityUnit, "Quantity unit");
        if (terms.UnitPrice <= 0 || terms.Quantity <= 0)
            throw new DomainException("Price and quantity must be positive. Leave them empty if not stated.");
        if (terms.DeliveryCost < 0) throw new DomainException("Delivery cost cannot be negative.");
        // The database stores moments in UTC.
        Terms = terms with { ValidUntil = terms.ValidUntil?.ToUniversalTime() };
        ReceivedAt = now;
    }

    /// <summary>Everything that stops this quote from being bought. Empty means it can be compared.</summary>
    public IReadOnlyList<QuoteProblem> FindProblems(MaterialRequest request, decimal vatRate, DateTimeOffset now)
    {
        var problems = new List<QuoteProblem>();
        void Check(bool isProblem, QuoteProblem problem) { if (isProblem) problems.Add(problem); }

        Check(Terms.UnitPrice is null, QuoteProblem.MissingPrice);
        Check(Terms.Currency is null, QuoteProblem.MissingCurrency);
        Check(Terms.PriceUnit is null, QuoteProblem.MissingPriceUnit);
        Check(Terms.PriceIncludesVat is null, QuoteProblem.MissingVat);
        Check(Terms.Quantity is null || Terms.QuantityUnit is null, QuoteProblem.MissingQuantity);
        Check(Terms.DeliveryCost is null, QuoteProblem.MissingDeliveryCost);
        Check(Terms.DeliveryDate is null, QuoteProblem.MissingDeliveryDate);
        Check(Terms.ValidUntil is null, QuoteProblem.MissingValidity);
        Check(string.IsNullOrWhiteSpace(Terms.PaymentTerms), QuoteProblem.MissingPaymentTerms);

        Check(Terms.Currency is not (null or "EGP"), QuoteProblem.NotInEgp);
        Check(Terms.ValidUntil <= now, QuoteProblem.Expired);
        Check(Terms.DeliveryDate < CairoTime.Today(now), QuoteProblem.DeliveryDatePassed);
        var wrongUnit = (Terms.PriceUnit is { } priceUnit && !Units.CanConvert(priceUnit, request.Unit))
            || (Terms.QuantityUnit is { } unit && !Units.CanConvert(unit, request.Unit));
        Check(wrongUnit, QuoteProblem.WrongUnit);
        Check(!wrongUnit && Terms is { Quantity: { } quantity, QuantityUnit: { } quantityUnit }
            && Units.Convert(quantity, quantityUnit, request.Unit) < request.Quantity, QuoteProblem.QuantityTooSmall);

        if (problems.Count == 0)
            try { CostFor(request, vatRate); }
            catch (DomainException) { problems.Add(QuoteProblem.UnusableTotal); }
        return problems;
    }

    /// <summary>
    /// Price of one unit before VAT and delivery, so quotes can be compared across purchases. Null if something is missing.
    /// </summary>
    public decimal? PriceBeforeVat(Unit unit, decimal vatRate)
    {
        if (Terms is not { UnitPrice: { } price, Currency: "EGP", PriceUnit: { } priceUnit, PriceIncludesVat: { } included }) return null;
        if (!Units.CanConvert(unit, priceUnit)) return null;
        var perUnit = Math.Round(Units.Convert(1, unit, priceUnit) * price / (included ? 1 + vatRate : 1), 2, MidpointRounding.AwayFromZero);
        return perUnit > 0 ? perUnit : null;
    }

    /// <summary>True in the last quarter of its life, and never earlier than a day before the end.</summary>
    public bool ExpiresSoon(DateTimeOffset now)
    {
        if (Terms.ValidUntil is not { } end || end <= now) return false;
        var quarter = (end - ReceivedAt) / 4;
        return end - now <= (quarter < TimeSpan.FromDays(1) ? quarter : TimeSpan.FromDays(1));
    }

    /// <summary>Cost of the requested quantity. Call only when FindProblems is empty.</summary>
    public LandedCost CostFor(MaterialRequest request, decimal vatRate) => LandedCost.Calculate(
        request.Quantity, request.Unit, Terms.UnitPrice!.Value, Terms.PriceUnit!.Value,
        Terms.PriceIncludesVat!.Value, vatRate, Terms.DeliveryCost!.Value);
}

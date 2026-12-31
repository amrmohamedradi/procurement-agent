namespace Mowared.Domain;

/// <summary>What a purchase really costs, in EGP. Plain arithmetic: the AI model never calculates it.</summary>
public sealed record LandedCost(decimal GoodsBeforeVat, decimal Vat, decimal Delivery)
{
    public decimal Total => GoodsBeforeVat + Vat + Delivery;

    public static LandedCost Calculate(
        decimal quantity, Unit quantityUnit,
        decimal unitPrice, Unit priceUnit,
        bool priceIncludesVat, decimal vatRate, decimal delivery)
    {
        if (quantity <= 0) throw new DomainException("Quantity must be positive.");
        if (unitPrice <= 0) throw new DomainException("Unit price must be positive.");
        if (delivery < 0) throw new DomainException("Delivery cost cannot be negative.");
        if (vatRate is < 0 or >= 1) throw new DomainException("VAT rate must be between 0 and 1.");

        var cost = Split(quantity, quantityUnit, unitPrice, priceUnit, priceIncludesVat, vatRate, delivery);
        if (cost.GoodsBeforeVat <= 0) throw new DomainException("The total is too small.");
        if (cost.Total >= 100_000_000_000_000m) throw new DomainException("The total is too large.");
        return cost;
    }

    private static LandedCost Split(decimal quantity, Unit quantityUnit, decimal unitPrice, Unit priceUnit,
        bool priceIncludesVat, decimal vatRate, decimal delivery)
    {
        // Convert the quantity into the unit the supplier priced in, then multiply once.
        var quoted = Round(Units.Convert(quantity, quantityUnit, priceUnit) * unitPrice);

        if (priceIncludesVat)
        {
            var beforeVat = Round(quoted / (1 + vatRate));
            return new LandedCost(beforeVat, quoted - beforeVat, Round(delivery));
        }

        return new LandedCost(quoted, Round(quoted * vatRate), Round(delivery));
    }

    private static decimal Round(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);
}

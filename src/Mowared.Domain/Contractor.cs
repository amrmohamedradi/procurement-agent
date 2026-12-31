namespace Mowared.Domain;

/// <summary>A contracting company. This is the tenant: all other data belongs to one.</summary>
public sealed class Contractor
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();
    public string Name { get; private set; } = null!;
    public decimal VatRate { get; private set; }

    private Contractor() { }

    public Contractor(string name, decimal vatRate = 0.14m)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new DomainException("Name is required.");
        if (vatRate is < 0 or >= 1) throw new DomainException("VAT rate must be between 0 and 1.");
        Name = name.Trim();
        VatRate = vatRate;
    }
}

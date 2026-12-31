namespace Mowared.Domain;

/// <summary>
/// Base for every row that belongs to one contractor. ContractorId is part of every
/// foreign key in the database, so a row can never point at another contractor's data.
/// </summary>
public abstract class TenantEntity
{
    public Guid Id { get; private set; } = Guid.CreateVersion7();
    public Guid ContractorId { get; private set; }

    protected TenantEntity() { }

    protected TenantEntity(Guid contractorId)
    {
        if (contractorId == Guid.Empty) throw new DomainException("A contractor is required.");
        ContractorId = contractorId;
    }

    protected static string Required(string value, string field) =>
        string.IsNullOrWhiteSpace(value) ? throw new DomainException($"{field} is required.") : value.Trim();
}

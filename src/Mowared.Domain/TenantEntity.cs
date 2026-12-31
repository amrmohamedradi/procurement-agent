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
        string.IsNullOrWhiteSpace(value) ? throw new DomainException($"{field} is required.") : Storable(value, field)!.Trim();

    /// <summary>JSON such as "Rejected, AnotherRound" parses into a number that no name stands for.</summary>
    protected static T Defined<T>(T value, string field) where T : struct, Enum =>
        Enum.IsDefined(value) ? value : throw new DomainException($"{field} is not a known value.");

    /// <summary>PostgreSQL text cannot hold the NUL character.</summary>
    protected static string? Storable(string? value, string field) =>
        value?.Contains('\0') == true ? throw new DomainException($"{field} contains an invalid character.") : value;

    /// <summary>The database keeps 4 decimals. Refuse more, because rounding silently would change the price.</summary>
    protected static decimal? Storable(decimal? value, string field) =>
        value is { } number && (decimal.Round(number, 4) != number || Math.Abs(number) >= 1_000_000_000_000m)
            ? throw new DomainException($"{field} must have at most 4 decimals and be below one trillion.")
            : value;
}

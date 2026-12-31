namespace Mowared.Domain;

public sealed class Site : TenantEntity
{
    public string Name { get; private set; } = null!;
    public string Address { get; private set; } = null!;

    private Site() { }

    public Site(Guid contractorId, string name, string address) : base(contractorId)
    {
        Name = Required(name, "Name");
        Address = Required(address, "Address");
    }
}

/// <summary>Example: "rebar-16", حديد تسليح 16 مم, ordered in tonnes.</summary>
public sealed class Material : TenantEntity
{
    public string Code { get; private set; } = null!;
    public string NameAr { get; private set; } = null!;
    public string NameEn { get; private set; } = null!;
    public Unit DefaultUnit { get; private set; }

    private Material() { }

    public Material(Guid contractorId, string code, string nameAr, string nameEn, Unit defaultUnit) : base(contractorId)
    {
        Code = Required(code, "Code");
        NameAr = Required(nameAr, "Arabic name");
        NameEn = Required(nameEn, "English name");
        DefaultUnit = Defined(defaultUnit, "Unit");
    }
}

/// <summary>Suppliers are private to a contractor, so delivery history and prices never mix.</summary>
public sealed class Supplier : TenantEntity
{
    public string Name { get; private set; } = null!;
    public string Contact { get; private set; } = null!;

    private Supplier() { }

    public Supplier(Guid contractorId, string name, string contact) : base(contractorId)
    {
        Name = Required(name, "Name");
        Contact = Required(contact, "Contact");
    }
}

/// <summary>Which supplier sells which material. Decides who receives an RFQ.</summary>
public sealed class SupplierMaterial : TenantEntity
{
    public Guid SupplierId { get; private set; }
    public Guid MaterialId { get; private set; }

    private SupplierMaterial() { }

    public SupplierMaterial(Supplier supplier, Material material) : base(supplier.ContractorId)
    {
        if (material.ContractorId != ContractorId)
            throw new DomainException("Supplier and material belong to different contractors.");
        SupplierId = supplier.Id;
        MaterialId = material.Id;
    }
}

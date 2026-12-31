using Microsoft.EntityFrameworkCore;
using Mowared.Domain;
using Mowared.Infrastructure;
using Npgsql;

namespace Mowared.Integration.Tests;

public sealed record TestTenant(Guid? ContractorId) : ITenantContext;

/// <summary>Creates a throwaway database, applies the real migrations, and drops it afterwards.</summary>
public sealed class DatabaseFixture : IAsyncLifetime
{
    public string OwnerConnection { get; } = new NpgsqlConnectionStringBuilder(
        Environment.GetEnvironmentVariable("MOWARED_TEST_DB")
        ?? "Host=localhost;Port=5432;Username=mowared;Password=mowared_dev")
    { Database = $"mowared_test_{Guid.NewGuid():N}" }.ConnectionString;

    public string AppConnection => new NpgsqlConnectionStringBuilder(OwnerConnection)
        { Username = "mowared_web_test", Password = "mowared_web_test" }.ConnectionString;

    /// <summary>Connects the way the running app does: limited login, one contractor.</summary>
    public MowaredDbContext Open(Guid? contractorId) => new(
        new DbContextOptionsBuilder<MowaredDbContext>().UseMowaredDatabase(AppConnection).Options,
        new TestTenant(contractorId));

    /// <summary>Skips row security, to prove that constraints and triggers hold on their own.</summary>
    public MowaredDbContext OpenAsOwner(Guid? contractorId = null) =>
        DatabaseSetup.OpenAsOwner(OwnerConnection, contractorId);

    public Task InitializeAsync() => DatabaseSetup.MigrateAsync(OwnerConnection, AppConnection);

    public async Task DisposeAsync()
    {
        await using var db = OpenAsOwner();
        await db.Database.EnsureDeletedAsync();
    }
}

[CollectionDefinition("database")]
public sealed class DatabaseCollection : ICollectionFixture<DatabaseFixture>;

/// <summary>One contractor with a request, a quote and a draft waiting for a decision.</summary>
public sealed class Scenario
{
    public static readonly DateTimeOffset Now = new(2027, 1, 10, 9, 0, 0, TimeSpan.Zero);

    public Contractor Contractor { get; } = new("Nile Build");
    public User Manager { get; }
    public User Officer { get; }
    public MaterialRequest Request { get; }
    public Quote Quote { get; }
    public PurchaseDraft Draft { get; }

    private Scenario()
    {
        var id = Contractor.Id;
        Manager = new User(id, $"m-{id}@example.test", "Manager", UserRole.Manager);
        Officer = new User(id, $"o-{id}@example.test", "Officer", UserRole.ProcurementOfficer);
        Site = new Site(id, "Tower", "Assiut");
        Material = new Material(id, "rebar-16", "حديد تسليح 16 مم", "Rebar 16mm", Unit.Tonne);
        Supplier = new Supplier(id, "Supplier A", "a@example.test");
        Request = new MaterialRequest(Officer, Site, Material, 40, Unit.Tonne, new DateOnly(2027, 1, 20), Now);
        Rfq = new Rfq(Request, Supplier, 1, Now);
        Quote = new Quote(Rfq, new QuoteTerms(38_000, "EGP", Unit.Tonne, false, 40, Unit.Tonne, 20_000,
            new DateOnly(2027, 1, 15), Now.AddDays(2), "Cash on delivery"), Now);
        Draft = new PurchaseDraft(Contractor, Request, Quote, Now);
    }

    public Site Site { get; }
    public Material Material { get; }
    public Supplier Supplier { get; }
    public Rfq Rfq { get; }

    public static async Task<Scenario> SaveAsync(DatabaseFixture fixture)
    {
        var s = new Scenario();
        await using var db = fixture.OpenAsOwner(s.Contractor.Id);
        db.AddRange(s.Contractor, s.Manager, s.Officer, s.Site, s.Material, s.Supplier, s.Request, s.Rfq, s.Quote, s.Draft);
        await db.SaveChangesAsync();
        return s;
    }
}

using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;
using Mowared.Application;
using Mowared.Domain;
using Mowared.Infrastructure;

namespace Mowared.Api;

public sealed record CreateSiteRequest([property: Required, MaxLength(200)] string Name, [property: Required, MaxLength(500)] string Address);
public sealed record CreateMaterialRequest(
    [property: Required, MaxLength(50)] string Code, [property: Required, MaxLength(200)] string NameAr,
    [property: Required, MaxLength(200)] string NameEn, [property: Required] Unit? DefaultUnit);
public sealed record CreateSupplierRequest(
    [property: Required, MaxLength(200)] string Name, [property: Required, MaxLength(200)] string Contact,
    [property: Required, MinLength(1), MaxLength(100)] Guid[] MaterialIds);

public sealed record SiteResponse(Guid Id, string Name, string Address);
public sealed record MaterialResponse(Guid Id, string Code, string NameAr, string NameEn, Unit DefaultUnit);
public sealed record SupplierResponse(Guid Id, string Name, string Contact, IReadOnlyList<Guid> MaterialIds);

public static class CatalogueEndpoints
{
    public static void MapCatalogue(this IEndpointRouteBuilder app)
    {
        var read = app.MapGroup("/api").WithTags("Catalogue");
        var write = app.MapGroup("/api").WithTags("Catalogue").RequireAuthorization(Roles.Buyers);

        read.MapGet("/sites", async (MowaredDbContext db, CancellationToken ct) => TypedResults.Ok(
            await db.Sites.OrderBy(s => s.Name).Select(s => new SiteResponse(s.Id, s.Name, s.Address)).ToListAsync(ct)));
        read.MapGet("/materials", async (MowaredDbContext db, CancellationToken ct) => TypedResults.Ok(
            await db.Materials.OrderBy(m => m.Code)
                .Select(m => new MaterialResponse(m.Id, m.Code, m.NameAr, m.NameEn, m.DefaultUnit)).ToListAsync(ct)));
        write.MapGet("/suppliers", async (MowaredDbContext db, CancellationToken ct) => TypedResults.Ok(
            await db.Suppliers.OrderBy(s => s.Name).Select(s => new SupplierResponse(s.Id, s.Name, s.Contact,
                db.SupplierMaterials.Where(m => m.SupplierId == s.Id).Select(m => m.MaterialId).ToList())).ToListAsync(ct)));

        write.MapPost("/sites", async (CreateSiteRequest body, PurchaseStore store, CurrentUser current, CancellationToken ct) =>
        {
            var site = new Site(current.User.ContractorId, body.Name, body.Address);
            store.Db.Add(site);
            store.Audit(current.User, "site.created", site, body, store.Now);
            await store.SaveAsync(ct);
            return TypedResults.Created("/api/sites", new SiteResponse(site.Id, site.Name, site.Address));
        });

        write.MapPost("/materials", async (CreateMaterialRequest body, PurchaseStore store, CurrentUser current, CancellationToken ct) =>
        {
            var m = new Material(current.User.ContractorId, body.Code, body.NameAr, body.NameEn, body.DefaultUnit!.Value);
            store.Db.Add(m);
            store.Audit(current.User, "material.created", m, body, store.Now);
            await store.SaveAsync(ct, "This material code is already in use.");
            return TypedResults.Created("/api/materials", new MaterialResponse(m.Id, m.Code, m.NameAr, m.NameEn, m.DefaultUnit));
        });

        write.MapPost("/suppliers", async (CreateSupplierRequest body, PurchaseStore store, CurrentUser current, CancellationToken ct) =>
        {
            var ids = body.MaterialIds.Distinct().ToList();
            var materials = await store.Db.Materials.Where(m => ids.Contains(m.Id)).ToListAsync(ct);
            if (materials.Count != ids.Count) throw new NotFoundException("Material");
            var supplier = new Supplier(current.User.ContractorId, body.Name, body.Contact);
            store.Db.Add(supplier);
            store.Db.AddRange(materials.Select(m => new SupplierMaterial(supplier, m)));
            store.Audit(current.User, "supplier.created", supplier, body, store.Now);
            await store.SaveAsync(ct);
            return TypedResults.Created("/api/suppliers", new SupplierResponse(supplier.Id, supplier.Name, supplier.Contact, ids));
        });
    }
}

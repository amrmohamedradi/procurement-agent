using Microsoft.EntityFrameworkCore;
using Mowared.Application;
using Mowared.Application.Reading;
using Mowared.Domain;
using Mowared.Infrastructure;

namespace Mowared.Api;

public sealed record AlertResponse(AlertKind Kind, Guid RequestId, string MaterialAr, string MaterialEn, decimal Quantity, Unit Unit, string Site,
    string Supplier, DateTimeOffset? Until, decimal? Difference);
/// <summary>Prices are before VAT and without delivery, for one unit of the material.</summary>
public sealed record PriceResponse(Guid RequestId, string Supplier, DateTimeOffset At, decimal Price);
public sealed record PriceHistoryResponse(Unit Unit, MarketResponse? Market, IReadOnlyList<PriceResponse> Prices);
public sealed record MarketResponse(decimal Median, int Quotes, int Days, Unit Unit)
{
    public static MarketResponse? From(MarketPrice? market, Unit unit) => market is null ? null : new(market.Median, market.Quotes, MarketPrice.Days, unit);
}
public sealed record FileResponse(Guid MessageId, string Name, string ContentType);

/// <summary>Price history, alerts and suppliers' files. All of it shows prices, so site engineers get none of it.</summary>
public static class InsightEndpoints
{
    private const int HistoryDays = 180;

    public static void MapInsights(this IEndpointRouteBuilder app)
    {
        var buyers = app.MapGroup("/api").WithTags("Insights").RequireAuthorization(Roles.Buyers);

        buyers.MapGet("/alerts", async (PurchaseStore store, CancellationToken ct) =>
        {
            var alerts = await store.AlertsAsync(ct);
            var ids = alerts.Select(a => a.RequestId).Distinct().ToList();
            var requests = await (
                from r in store.Db.MaterialRequests
                where ids.Contains(r.Id)
                join m in store.Db.Materials on r.MaterialId equals m.Id
                join s in store.Db.Sites on r.SiteId equals s.Id
                select new { r.Id, m.NameAr, m.NameEn, r.Quantity, r.Unit, Site = s.Name }).ToDictionaryAsync(r => r.Id, ct);
            var suppliers = await store.Db.Suppliers.ToDictionaryAsync(s => s.Id, s => s.Name, ct);
            return TypedResults.Ok(alerts.Select(a =>
            {
                var r = requests[a.RequestId];
                return new AlertResponse(a.Kind, r.Id, r.NameAr, r.NameEn, r.Quantity, r.Unit, r.Site, suppliers[a.SupplierId], a.Until, a.Difference);
            }).ToList());
        });

        buyers.MapGet("/materials/{id:guid}/prices", async (Guid id, PurchaseStore store, CancellationToken ct) =>
        {
            var material = await store.Db.Materials.SingleOrDefaultAsync(m => m.Id == id, ct) ?? throw new NotFoundException("Material");
            var now = store.Now;
            var prices = await store.PricesAsync([id], now.AddDays(-HistoryDays), ct);
            var suppliers = await store.Db.Suppliers.ToDictionaryAsync(s => s.Id, s => s.Name, ct);
            return TypedResults.Ok(new PriceHistoryResponse(material.DefaultUnit, MarketResponse.From(PurchaseStore.Market(prices, id, null, now), material.DefaultUnit),
                [.. prices.Select(p => new PriceResponse(p.RequestId, suppliers[p.SupplierId], p.At, p.Price))]));
        });

        // The body is the file itself. The name is only a label, and the type is read from the content.
        buyers.MapPost("/rfqs/{id:guid}/files", async (Guid id, string? name, HttpRequest request, FileReadingService files, MowaredDbContext db, CurrentUser current, CancellationToken ct) =>
        {
            var (message, reading) = await files.ReceiveAsync(current.User, id, name, await ReadAsync(request.Body, ct), ct);
            var file = await FilesOf(db, [message.Id], ct);
            return TypedResults.Ok(new { messageId = message.Id, message.Text, file = file[message.Id], reading = reading is null ? null : ReadingResponse.From(message.Id, reading) });
        }).RequireRateLimiting(Authentication.ReadingLimit);

        buyers.MapGet("/messages/{id:guid}/file", async (Guid id, MowaredDbContext db, CancellationToken ct) =>
        {
            var file = await db.MessageFiles.SingleOrDefaultAsync(f => f.MessageId == id, ct) ?? throw new NotFoundException("File");
            // A PDF can hold scripts and links, so the browser saves it instead of opening it on our address.
            return file.ContentType == "application/pdf" ? Results.File(file.Content, file.ContentType, file.Name) : Results.File(file.Content, file.ContentType);
        });
    }

    public static async Task<Dictionary<Guid, FileResponse>> FilesOf(MowaredDbContext db, IReadOnlyCollection<Guid> messageIds, CancellationToken ct) =>
        await db.MessageFiles.Where(f => messageIds.Contains(f.MessageId))
            .Select(f => new FileResponse(f.MessageId, f.Name, f.ContentType)).ToDictionaryAsync(f => f.MessageId, ct);

    /// <summary>Stops one byte after the limit, whatever length the sender claims.</summary>
    private static async Task<byte[]> ReadAsync(Stream body, CancellationToken ct)
    {
        using var content = new MemoryStream();
        var buffer = new byte[81920];
        for (int read; content.Length <= MessageFile.MaxBytes && (read = await body.ReadAsync(buffer, ct)) > 0;) content.Write(buffer, 0, read);
        return content.ToArray();
    }
}

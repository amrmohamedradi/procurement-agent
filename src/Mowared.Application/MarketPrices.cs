using Microsoft.EntityFrameworkCore;
using Mowared.Domain;

namespace Mowared.Application;

/// <summary>One supplier's price for one purchase: before VAT, without delivery, in the material's own unit.</summary>
public sealed record PricePoint(Guid MaterialId, Guid RequestId, Guid SupplierId, DateTimeOffset At, decimal Price);

public sealed partial class PurchaseStore
{
    /// <summary>The last price of each supplier in each purchase. Prices we cannot compare, such as USD or unknown VAT, are left out.</summary>
    public async Task<IReadOnlyList<PricePoint>> PricesAsync(IReadOnlyCollection<Guid> materialIds, DateTimeOffset since, CancellationToken cancellationToken)
    {
        var vatRate = await db.Contractors.Select(c => c.VatRate).SingleAsync(cancellationToken);
        var rows = await (
            from quote in db.Quotes
            join rfq in db.Rfqs on quote.RfqId equals rfq.Id
            join request in db.MaterialRequests on quote.RequestId equals request.Id
            join material in db.Materials on request.MaterialId equals material.Id
            where materialIds.Contains(material.Id) && quote.ReceivedAt >= since
            select new { Quote = quote, rfq.SupplierId, rfq.Round, MaterialId = material.Id, material.DefaultUnit }).ToListAsync(cancellationToken);
        return [.. rows.GroupBy(r => (r.Quote.RequestId, r.SupplierId))
            .Select(g => g.OrderByDescending(r => r.Round).ThenByDescending(r => r.Quote.ReceivedAt).ThenByDescending(r => r.Quote.Id).First())
            .Select(r => (Row: r, Price: r.Quote.PriceBeforeVat(r.DefaultUnit, vatRate)))
            .Where(r => r.Price is not null)
            .Select(r => new PricePoint(r.Row.MaterialId, r.Row.Quote.RequestId, r.Row.SupplierId, r.Row.Quote.ReceivedAt, r.Price!.Value))
            .OrderBy(p => p.At)];
    }

    public static DateTimeOffset MarketStart(DateTimeOffset now) => now.AddDays(-MarketPrice.Days);

    /// <summary>Compares with other purchases only. Otherwise the quotes being judged would set their own standard.</summary>
    public static MarketPrice? Market(IEnumerable<PricePoint> prices, Guid materialId, Guid? exceptRequestId, DateTimeOffset now) =>
        MarketPrice.From(prices.Where(p => p.MaterialId == materialId && p.RequestId != exceptRequestId && p.At >= MarketStart(now)).Select(p => p.Price));

    public async Task<MarketPrice?> MarketAsync(MaterialRequest request, DateTimeOffset now, CancellationToken cancellationToken) =>
        Market(await PricesAsync([request.MaterialId], MarketStart(now), cancellationToken), request.MaterialId, request.Id, now);
}

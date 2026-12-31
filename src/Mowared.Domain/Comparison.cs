namespace Mowared.Domain;

/// <summary>How many past orders a supplier delivered, and how many arrived by the promised date.</summary>
public sealed record DeliveryRecord(int OnTime, int Total)
{
    public static readonly DeliveryRecord None = new(0, 0);

    /// <summary>0 to 100. Two imaginary orders, one on time, keep a single delivery from meaning 0 or 100.</summary>
    public decimal Score => 100m * (OnTime + 1) / (Total + 2);
}

public sealed record Offer(Quote Quote, Guid SupplierId, DeliveryRecord Record);

/// <summary>Each part is 0 to 100. The parts are shown to the manager, not only the result.</summary>
public sealed record Score(decimal Cost, decimal Reliability, decimal Delivery)
{
    public const decimal CostWeight = 0.60m, ReliabilityWeight = 0.25m, DeliveryWeight = 0.15m;
    public decimal Total => Math.Round(
        Cost * CostWeight + Reliability * ReliabilityWeight + Delivery * DeliveryWeight, 1, MidpointRounding.AwayFromZero);
}

public sealed record RankedOffer(Offer Offer, LandedCost? Cost, Score? Score, int DaysLate, IReadOnlyList<QuoteProblem> Problems);

/// <summary>Ranks offers with fixed rules. See docs/COMPARISON.md. No AI is involved.</summary>
public static class Comparison
{
    private const int PointsLostPerDayLate = 10;

    /// <summary>Best first. Offers with problems come last, without a score, so they can never be recommended.</summary>
    public static IReadOnlyList<RankedOffer> Rank(
        MaterialRequest request, IEnumerable<Offer> offers, decimal vatRate, DateTimeOffset now)
    {
        var checkedOffers = offers.Select(offer =>
        {
            var problems = offer.Quote.FindProblems(request, vatRate, now);
            return (Offer: offer, Problems: problems, Cost: problems.Count == 0 ? offer.Quote.CostFor(request, vatRate) : null);
        }).ToList();

        var cheapest = checkedOffers.Min(o => o.Cost?.Total);

        return checkedOffers.Select(o =>
            {
                var late = o.Offer.Quote.Terms.DeliveryDate is { } date
                    ? Math.Max(0, date.DayNumber - request.NeededBy.DayNumber) : 0;
                var score = o.Cost is null ? null : new Score(
                    Round(100m * cheapest!.Value / o.Cost.Total),
                    Round(o.Offer.Record.Score),
                    Math.Max(0, 100 - PointsLostPerDayLate * Math.Min(late, 10)));
                return new RankedOffer(o.Offer, o.Cost, score, late, o.Problems);
            })
            .OrderByDescending(o => o.Score?.Total ?? -1)
            .ThenBy(o => o.Cost?.Total)
            .ThenBy(o => o.Offer.Quote.Terms.DeliveryDate)
            .ThenBy(o => o.Offer.Quote.Id)
            .ToList();
    }

    private static decimal Round(decimal value) => Math.Round(value, 1, MidpointRounding.AwayFromZero);
}

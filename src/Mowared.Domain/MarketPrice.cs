namespace Mowared.Domain;

/// <summary>What this contractor was recently quoted for one material. It warns, and never changes a score.</summary>
public sealed record MarketPrice(decimal Median, int Quotes)
{
    public const int Days = 30, MinimumQuotes = 3;
    public const decimal FarFrom = 0.10m;

    /// <summary>Null when there are too few quotes to say anything. The median ignores one absurd price, an average would not.</summary>
    public static MarketPrice? From(IEnumerable<decimal> prices)
    {
        var sorted = prices.Order().ToList();
        if (sorted.Count < MinimumQuotes) return null;
        var middle = sorted.Count / 2;
        return new MarketPrice(sorted.Count % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2, sorted.Count);
    }

    /// <summary>0.12 means 12% above the market.</summary>
    public decimal Difference(decimal price) => price / Median - 1;

    /// <summary>Too cheap counts as well: it can be a typing mistake, a wrong unit or a trap.</summary>
    public bool IsFar(decimal price) => Math.Abs(Difference(price)) > FarFrom;
}

namespace Mowared.Domain;

public enum Unit { Kilogram, Tonne, CementBag50Kg, Piece, ThousandPieces, CubicMetre }

public static class Units
{
    private enum Dimension { Mass, Count, Volume }

    private static (Dimension Dimension, decimal Factor) Describe(Unit unit) => unit switch
    {
        Unit.Kilogram => (Dimension.Mass, 1m),
        Unit.CementBag50Kg => (Dimension.Mass, 50m),
        Unit.Tonne => (Dimension.Mass, 1000m),
        Unit.Piece => (Dimension.Count, 1m),
        Unit.ThousandPieces => (Dimension.Count, 1000m),
        Unit.CubicMetre => (Dimension.Volume, 1m),
        _ => throw new ArgumentOutOfRangeException(nameof(unit), unit, null),
    };

    public static bool CanConvert(Unit from, Unit to) => Describe(from).Dimension == Describe(to).Dimension;

    public static decimal Convert(decimal value, Unit from, Unit to)
    {
        var (source, target) = (Describe(from), Describe(to));
        if (source.Dimension != target.Dimension)
            throw new DomainException($"Cannot convert {from} to {to}.");
        return value * source.Factor / target.Factor;
    }
}

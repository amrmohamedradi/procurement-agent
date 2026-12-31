using Mowared.Domain;

namespace Mowared.Domain.Tests;

public class LandedCostTests
{
    [Fact]
    public void The_lower_unit_price_can_be_the_more_expensive_offer()
    {
        var a = LandedCost.Calculate(40, Unit.Tonne, 38_000, Unit.Tonne, priceIncludesVat: false, 0.14m, delivery: 20_000);
        var b = LandedCost.Calculate(40, Unit.Tonne, 42_500, Unit.Tonne, priceIncludesVat: true, 0.14m, delivery: 0);

        Assert.Equal(1_752_800m, a.Total);
        Assert.Equal(1_700_000m, b.Total);
    }

    [Fact]
    public void Price_per_kilogram_equals_the_same_price_per_tonne() =>
        Assert.Equal(
            LandedCost.Calculate(40, Unit.Tonne, 38_000, Unit.Tonne, false, 0.14m, 0),
            LandedCost.Calculate(40, Unit.Tonne, 38, Unit.Kilogram, false, 0.14m, 0));

    [Fact]
    public void Vat_split_always_adds_back_to_the_quoted_price()
    {
        var cost = LandedCost.Calculate(3, Unit.Piece, 33.33m, Unit.Piece, true, 0.14m, 0);
        Assert.Equal(99.99m, cost.Total);
        Assert.Equal(87.71m, cost.GoodsBeforeVat);
    }

    [Theory]
    [InlineData(Unit.CementBag50Kg, Unit.Tonne, 20, 1)]
    [InlineData(Unit.Piece, Unit.ThousandPieces, 5000, 5)]
    public void Units_convert(Unit from, Unit to, int value, int expected) =>
        Assert.Equal(expected, Units.Convert(value, from, to));

    [Fact]
    public void Mass_does_not_convert_to_volume() =>
        Assert.Throws<DomainException>(() => Units.Convert(1, Unit.Tonne, Unit.CubicMetre));
}

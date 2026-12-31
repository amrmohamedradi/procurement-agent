using Mowared.Domain;

namespace Mowared.Domain.Tests;

public class ComparisonTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 10, 9, 0, 0, TimeSpan.Zero);
    private static readonly QuoteTerms Base = new(40_000, "EGP", Unit.Tonne, false, 40, Unit.Tonne, 0,
        new DateOnly(2027, 1, 15), Now.AddDays(2), "Cash");

    private readonly Contractor _contractor = new("Nile Build");
    private readonly MaterialRequest _request;

    public ComparisonTests()
    {
        var engineer = new User(_contractor.Id, "e@example.test", "E", UserRole.SiteEngineer);
        _request = new MaterialRequest(engineer, new Site(_contractor.Id, "Tower", "Assiut"),
            new Material(_contractor.Id, "rebar-16", "حديد", "Rebar", Unit.Tonne), 40, Unit.Tonne, new DateOnly(2027, 1, 20), Now);
    }

    private Offer Offer(QuoteTerms terms, DeliveryRecord? record = null)
    {
        var supplier = new Supplier(_contractor.Id, "S", "s@example.test");
        return new Offer(new Quote(new Rfq(_request, supplier, 1, Now), terms, Now), supplier.Id, record ?? DeliveryRecord.None);
    }

    private IReadOnlyList<RankedOffer> Rank(params Offer[] offers) => Comparison.Rank(_request, offers, 0.14m, Now);

    [Fact]
    public void Real_cost_decides_not_the_headline_price()
    {
        var headline = Offer(Base with { UnitPrice = 38_000, DeliveryCost = 20_000 });
        var cheaper = Offer(Base with { UnitPrice = 42_500, PriceIncludesVat = true });
        var ranked = Rank(headline, cheaper);
        Assert.Same(cheaper, ranked[0].Offer);
        Assert.Equal((100m, 97m), (ranked[0].Score!.Cost, ranked[1].Score!.Cost)); // 1,700,000 / 1,752,800
    }

    [Fact]
    public void Score_is_the_weighted_sum_of_its_parts()
    {
        var score = Rank(Offer(Base with { DeliveryDate = new DateOnly(2027, 1, 23) }, new DeliveryRecord(8, 8)))[0].Score!;
        Assert.Equal(new Score(100, 90, 70), score); // 9/10 on time, 3 days late
        Assert.Equal(93m, score.Total);              // 60 + 22.5 + 10.5
        Assert.Equal(1m, Score.CostWeight + Score.ReliabilityWeight + Score.DeliveryWeight);
    }

    [Fact]
    public void Unknown_supplier_scores_the_middle_and_one_late_delivery_is_not_zero()
    {
        Assert.Equal(50m, DeliveryRecord.None.Score);
        Assert.InRange(new DeliveryRecord(0, 1).Score, 33m, 34m);
    }

    [Fact]
    public void Expired_and_incomplete_offers_get_no_score_and_do_not_set_the_cheapest_price()
    {
        var good = Offer(Base);
        var ranked = Rank(
            Offer(Base with { UnitPrice = 1, ValidUntil = Now }),
            Offer(Base with { UnitPrice = 1, PriceIncludesVat = null, DeliveryCost = null }),
            good);
        Assert.Same(good, ranked[0].Offer);
        Assert.Equal(100m, ranked[0].Score!.Cost);
        Assert.All(ranked.Skip(1), o => Assert.Null(o.Score));
        Assert.Contains(ranked, o => o.Problems.SequenceEqual([QuoteProblem.Expired]));
        Assert.Contains(ranked, o => o.Problems.SequenceEqual([QuoteProblem.MissingVat, QuoteProblem.MissingDeliveryCost]));
    }

    [Fact]
    public void One_unusable_quote_does_not_break_the_comparison()
    {
        var ranked = Rank(Offer(Base), Offer(Base with { UnitPrice = 0.0001m, PriceUnit = Unit.Tonne, Quantity = 40 }),
            Offer(Base with { UnitPrice = 900_000_000_000, PriceUnit = Unit.Kilogram }), Offer(Base with { PriceUnit = Unit.CubicMetre }), Offer(Base with { Quantity = 1 }));
        Assert.Equal(5, ranked.Count);
        Assert.Single(ranked, o => o.Score is not null);
    }

    [Fact]
    public void Very_late_delivery_scores_zero_not_negative() =>
        Assert.Equal(0, Rank(Offer(Base with { DeliveryDate = DateOnly.MaxValue }))[0].Score!.Delivery);

    [Fact]
    public void No_offers_is_an_empty_list() => Assert.Empty(Rank());
}

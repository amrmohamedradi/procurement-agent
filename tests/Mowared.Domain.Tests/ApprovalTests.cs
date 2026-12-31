using Mowared.Domain;

namespace Mowared.Domain.Tests;

public class ApprovalTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 10, 9, 0, 0, TimeSpan.Zero);

    private readonly Contractor _contractor = new("Nile Build");
    private readonly MaterialRequest _request;
    private readonly Rfq _rfq;

    private static readonly QuoteTerms Complete = new(38_000, "EGP", Unit.Tonne, false, 40, Unit.Tonne, 20_000,
        new DateOnly(2027, 1, 15), Now.AddDays(2), "Cash on delivery");

    public ApprovalTests()
    {
        var rebar = new Material(_contractor.Id, "rebar-16", "حديد تسليح 16 مم", "Rebar 16mm", Unit.Tonne);
        _request = new MaterialRequest(Person(UserRole.SiteEngineer), new Site(_contractor.Id, "Tower", "Assiut"),
            rebar, 40, Unit.Tonne, new DateOnly(2027, 1, 20), Now);
        _rfq = new Rfq(_request, new Supplier(_contractor.Id, "Supplier A", "a@example.test"), 1, Now);
    }

    private User Person(UserRole role) => new(_contractor.Id, $"{role}@example.test", role.ToString(), role);
    private PurchaseDraft Draft(QuoteTerms? terms = null) =>
        new(_contractor, _request, new Quote(_rfq, terms ?? Complete, Now), Now);

    [Fact]
    public void Manager_approval_issues_an_order()
    {
        var draft = Draft();
        var order = new PurchaseOrder(new Decision(draft, Person(UserRole.Manager), DecisionKind.Approved, null, Now), Now);
        Assert.Equal(draft.Id, order.DraftId);
        Assert.Equal(1_752_800m, draft.Total);
    }

    [Theory]
    [InlineData(UserRole.SiteEngineer)]
    [InlineData(UserRole.ProcurementOfficer)]
    public void Other_roles_cannot_decide(UserRole role) =>
        Assert.Throws<DomainException>(() => new Decision(Draft(), Person(role), DecisionKind.Approved, null, Now));

    [Fact]
    public void Inactive_manager_cannot_decide()
    {
        var manager = Person(UserRole.Manager);
        manager.Deactivate();
        Assert.Throws<DomainException>(() => new Decision(Draft(), manager, DecisionKind.Approved, null, Now));
    }

    [Fact]
    public void Manager_of_another_contractor_cannot_decide()
    {
        var outsider = new User(new Contractor("Delta").Id, "m@delta.test", "M", UserRole.Manager);
        Assert.Throws<DomainException>(() => new Decision(Draft(), outsider, DecisionKind.Approved, null, Now));
    }

    [Theory]
    [InlineData(DecisionKind.Rejected)]
    [InlineData(DecisionKind.AnotherRound)]
    public void Only_an_approval_issues_an_order(DecisionKind kind)
    {
        var decision = new Decision(Draft(), Person(UserRole.Manager), kind, null, Now);
        Assert.Throws<DomainException>(() => new PurchaseOrder(decision, Now));
    }

    [Fact]
    public void Expired_quote_can_be_rejected_but_not_approved()
    {
        var (draft, manager, later) = (Draft(), Person(UserRole.Manager), Now.AddDays(2));
        Assert.Throws<DomainException>(() => new Decision(draft, manager, DecisionKind.Approved, null, later));
        Assert.Equal(DecisionKind.Rejected, new Decision(draft, manager, DecisionKind.Rejected, null, later).Kind);
    }

    [Fact]
    public void A_price_the_database_would_round_is_refused() =>
        Assert.Throws<DomainException>(() => new Quote(_rfq, Complete with { UnitPrice = 1.23456m }, Now));

    public static TheoryData<QuoteTerms> UnusableTerms => new()
    {
        Complete with { PriceIncludesVat = null },
        Complete with { DeliveryCost = null },
        Complete with { Currency = null },
        Complete with { Currency = "USD" },
        Complete with { ValidUntil = null },
        Complete with { ValidUntil = Now },
        Complete with { Quantity = 39 },
        Complete with { PriceUnit = Unit.CubicMetre },
    };

    [Theory]
    [MemberData(nameof(UnusableTerms))]
    public void Incomplete_expired_or_short_quotes_cannot_be_drafted(QuoteTerms terms) =>
        Assert.Throws<DomainException>(() => Draft(terms));
}

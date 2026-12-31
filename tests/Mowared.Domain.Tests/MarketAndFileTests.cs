using System.Text;
using Mowared.Domain;

namespace Mowared.Domain.Tests;

public class MarketAndFileTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 10, 9, 0, 0, TimeSpan.Zero);
    private readonly Rfq _rfq;

    public MarketAndFileTests()
    {
        var contractor = new Contractor("Nile Build");
        var request = new MaterialRequest(new User(contractor.Id, "e@example.test", "E", UserRole.SiteEngineer), new Site(contractor.Id, "Tower", "Assiut"),
            new Material(contractor.Id, "rebar-16", "حديد", "Rebar", Unit.Tonne), 40, Unit.Tonne, new DateOnly(2027, 1, 20), Now);
        _rfq = new Rfq(request, new Supplier(contractor.Id, "S", "s@example.test"), 1, Now);
    }

    private Quote Quoted(QuoteTerms terms) => new(_rfq, terms, Now);
    private static readonly QuoteTerms Base = new(42_000, "EGP", Unit.Tonne, false, 40, Unit.Tonne, 0, new DateOnly(2027, 1, 15), Now.AddDays(2), "Cash");

    [Fact]
    public void Market_needs_three_quotes_and_ignores_one_absurd_price()
    {
        Assert.Null(MarketPrice.From([40_000, 41_000]));
        Assert.Equal(new MarketPrice(41_000, 3), MarketPrice.From([400_000, 41_000, 40_000]));
        Assert.Equal(40_500, MarketPrice.From([1, 40_000, 41_000, 42_000])!.Median);
    }

    [Theory]
    [InlineData(44_000, false)] // exactly 10% is still normal
    [InlineData(44_001, true)]
    [InlineData(36_000, false)]
    [InlineData(35_999, true)] // suspiciously cheap
    public void Far_means_more_than_ten_percent_either_way(int price, bool far) =>
        Assert.Equal(far, new MarketPrice(40_000, 5).IsFar(price));

    [Fact]
    public void Prices_are_compared_before_vat_in_the_materials_unit()
    {
        Assert.Equal(42_000, Quoted(Base).PriceBeforeVat(Unit.Tonne, 0.14m));
        Assert.Equal(37_280.70m, Quoted(Base with { UnitPrice = 42.5m, PriceUnit = Unit.Kilogram, PriceIncludesVat = true }).PriceBeforeVat(Unit.Tonne, 0.14m));
        foreach (var unusable in new[] { Base with { PriceIncludesVat = null }, Base with { Currency = "USD" }, Base with { Currency = null }, Base with { PriceUnit = Unit.CubicMetre }, Base with { UnitPrice = null } })
            Assert.Null(Quoted(unusable).PriceBeforeVat(Unit.Tonne, 0.14m));
    }

    [Fact]
    public void A_quote_is_renewed_in_its_last_quarter_and_at_most_a_day_early()
    {
        bool Soon(TimeSpan life, TimeSpan left) => Quoted(Base with { ValidUntil = Now + life }).ExpiresSoon(Now + life - left);
        Assert.False(Soon(TimeSpan.FromDays(2), TimeSpan.FromHours(13)));
        Assert.True(Soon(TimeSpan.FromDays(2), TimeSpan.FromHours(12)));
        Assert.False(Soon(TimeSpan.FromDays(30), TimeSpan.FromHours(25)));
        Assert.True(Soon(TimeSpan.FromDays(30), TimeSpan.FromHours(24)));
        Assert.False(Soon(TimeSpan.FromDays(2), TimeSpan.Zero));
        Assert.False(Quoted(Base with { ValidUntil = null }).ExpiresSoon(Now));
    }

    [Theory]
    [InlineData("%PDF-1.7", "application/pdf")]
    [InlineData("RIFF\u0001\u0001\u0001\u0001WEBPVP8 ", "image/webp")]
    [InlineData("<svg onload=alert(1)>", null)]
    [InlineData("<html>", null)]
    [InlineData("RIFF\u0001\u0001\u0001\u0001WAVEfmt ", null)]
    [InlineData("", null)]
    public void The_content_decides_the_type(string content, string? type)
    {
        var bytes = Encoding.Latin1.GetBytes(content);
        if (type is null) Assert.Throws<DomainException>(() => MessageFile.TypeOf(bytes));
        else Assert.Equal(type, MessageFile.TypeOf(bytes));
    }

    [Theory]
    [InlineData(@"C:\quotes\عرض سعر.pdf", "عرض سعر.pdf")]
    [InlineData("../../etc/passwd", "passwd")]
    [InlineData("quote\u202Efdp.exe\r\n", "quotefdp.exe")]
    [InlineData(null, "file")]
    [InlineData("  ", "file")]
    public void File_names_are_only_labels(string? name, string saved) =>
        Assert.Equal(saved, new MessageFile(new SupplierMessage(_rfq, "", Now, hasFile: true), name, "%PDF-1.7"u8.ToArray()).Name);

    [Fact]
    public void A_file_never_becomes_a_quote_without_a_person()
    {
        var message = new SupplierMessage(_rfq, "الطن ب 42000", Now, hasFile: true);
        Assert.Throws<DomainException>(() => new Quote(_rfq, Base, Now, message, ActorType.Agent));
        Assert.Equal(message.Id, new Quote(_rfq, Base, Now, message).MessageId);
        Assert.Throws<DomainException>(() => new SupplierMessage(_rfq, "", Now)); // only a file may come without text
        Assert.Throws<DomainException>(() => new MessageFile(new SupplierMessage(_rfq, "x", Now), "a.pdf", "%PDF-1.7"u8.ToArray()));
        Assert.Throws<DomainException>(() => MessageFile.TypeOf(new byte[MessageFile.MaxBytes + 1]));
    }
}

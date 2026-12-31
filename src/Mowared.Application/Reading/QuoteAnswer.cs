using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using Mowared.Domain;

namespace Mowared.Application.Reading;

/// <summary>
/// The exact shape the model must fill in. It copies and quotes, and never calculates: "in 3 days" stays 3 days,
/// and our code turns it into a date.
/// </summary>
internal sealed record QuoteAnswer(
    QuoteAnswer.Number UnitPrice, QuoteAnswer.Word Currency, QuoteAnswer.Word PriceUnit, QuoteAnswer.YesNo PriceIncludesVat,
    QuoteAnswer.Number Quantity, QuoteAnswer.Word QuantityUnit, QuoteAnswer.DeliveryPrice DeliveryCost,
    QuoteAnswer.When DeliveryDate, QuoteAnswer.When ValidUntil, QuoteAnswer.Text PaymentTerms)
{
    internal sealed record Number(decimal? Value, string? Quote);
    internal sealed record Word(string? Value, string? Quote);
    internal sealed record YesNo(bool? Value, string? Quote);
    internal sealed record DeliveryPrice(decimal? Value, bool? PerUnit, string? Quote);
    internal sealed record When(int? Day, int? Month, int? Year, int? InDays, int? InHours, string? Weekday, string? Quote);
    internal sealed record Text(string? Quote);

    private static readonly JsonSerializerOptions Strict = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        NumberHandling = JsonNumberHandling.Strict,
    };

    /// <summary>Null when the reply does not have exactly this shape.</summary>
    public static QuoteAnswer? TryParse(string json)
    {
        try { return JsonSerializer.Deserialize<QuoteAnswer>(json, Strict); }
        catch (JsonException) { return null; }
    }

    public static readonly JsonNode Schema = Object(new()
    {
        ["unitPrice"] = Object(new() { ["value"] = Maybe("number"), ["quote"] = Maybe("string") }),
        ["currency"] = Object(new() { ["value"] = OneOf("EGP", "USD", "EUR", "SAR", "AED"), ["quote"] = Maybe("string") }),
        ["priceUnit"] = Object(new() { ["value"] = OneOf(Enum.GetNames<Unit>()), ["quote"] = Maybe("string") }),
        ["priceIncludesVat"] = Object(new() { ["value"] = Maybe("boolean"), ["quote"] = Maybe("string") }),
        ["quantity"] = Object(new() { ["value"] = Maybe("number"), ["quote"] = Maybe("string") }),
        ["quantityUnit"] = Object(new() { ["value"] = OneOf(Enum.GetNames<Unit>()), ["quote"] = Maybe("string") }),
        ["deliveryCost"] = Object(new() { ["value"] = Maybe("number"), ["perUnit"] = Maybe("boolean"), ["quote"] = Maybe("string") }),
        ["deliveryDate"] = Moment(),
        ["validUntil"] = Moment(),
        ["paymentTerms"] = Object(new() { ["quote"] = Maybe("string") }),
    });

    private static JsonObject Moment() => Object(new()
    {
        ["day"] = Maybe("integer"), ["month"] = Maybe("integer"), ["year"] = Maybe("integer"), ["inDays"] = Maybe("integer"), ["inHours"] = Maybe("integer"),
        ["weekday"] = OneOf(Enum.GetNames<DayOfWeek>()), ["quote"] = Maybe("string"),
    });

    private static JsonObject Object(Dictionary<string, JsonNode> fields) => new()
    {
        ["type"] = "object",
        ["properties"] = new JsonObject(fields.Select(f => KeyValuePair.Create(f.Key, (JsonNode?)f.Value))),
        ["required"] = new JsonArray([.. fields.Keys.Select(k => (JsonNode)k)]),
    };
    private static JsonObject Maybe(string type) => new() { ["type"] = new JsonArray(type, "null") };
    private static JsonObject OneOf(params string[] names) => new()
        { ["type"] = new JsonArray("string", "null"), ["enum"] = new JsonArray([.. names.Select(n => (JsonNode)n), null]) };
}

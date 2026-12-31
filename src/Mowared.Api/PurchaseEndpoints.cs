using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Mowared.Application;
using Mowared.Application.Agent;
using Mowared.Application.Reading;
using Mowared.Domain;
using Mowared.Infrastructure;

namespace Mowared.Api;

public sealed record CreatePurchaseRequest(Guid SiteId, Guid MaterialId, decimal Quantity, [property: Required] Unit? Unit, [property: Required] DateOnly? NeededBy);
public sealed record SendRfqsRequest([property: Range(1, 1000)] int Round);
public sealed record ReadMessageRequest([property: Required, MaxLength(QuoteReader.MaxLength)] string? Message);
public sealed record AgentResponse(AgentOutcome Outcome);
/// <summary>Check and Quotes use the field names of Terms, such as "unitPrice".</summary>
public sealed record ReadingResponse(Guid MessageId, QuoteTerms Terms, IReadOnlyList<string> Check, IReadOnlyDictionary<string, string> Quotes)
{
    public static ReadingResponse From(Guid messageId, QuoteReading r) => new(messageId, r.Terms, [.. r.Check.Select(Name)], r.Quotes.ToDictionary(q => Name(q.Key), q => q.Value));
    private static string Name(QuoteField field) => Name(field.ToString());
    public static string Name(string field) => JsonNamingPolicy.CamelCase.ConvertName(field);
}
public sealed record DraftRequest(Guid QuoteId);
public sealed record DecideRequest([property: Required] DecisionKind? Kind, [property: MaxLength(1000)] string? Note);
public sealed record DeliveryRequest([property: Required] DateOnly? DeliveredOn);

public enum RequestStatus { New, CollectingQuotes, AwaitingDecision, Ordered, Delivered }

public sealed record RequestResponse(Guid Id, string Site, string MaterialAr, string MaterialEn, decimal Quantity, Unit Unit,
    DateOnly NeededBy, string RequestedBy, DateTimeOffset CreatedAt, RequestStatus Status);
public sealed record RfqResponse(Guid Id, string Supplier, int Round, DateTimeOffset SentAt, bool HasQuote, bool IsRenewal);
/// <summary>The newest message of a supplier. Unclear lists the fields that stopped the agent.</summary>
public sealed record MessageResponse(Guid Id, Guid RfqId, string Text, DateTimeOffset ReceivedAt, ReplyState State, IReadOnlyList<string> Unclear, FileResponse? File);
/// <summary>Where a quote came from. ByAgent means that no person checked it before it was saved.</summary>
/// <param name="Newer">What the supplier wrote after this price. Until someone reads it, the price cannot be approved. Empty if it is a file that could not be read.</param>
public sealed record SourceResponse(bool ByAgent, string? Message, FileResponse? File, string? Newer, FileResponse? NewerFile);
/// <summary>How a price compares with other recent purchases. A warning only: it is not part of the score.</summary>
public sealed record MarketCheck(decimal Price, decimal Difference, bool Far);
public sealed record OfferResponse(Guid QuoteId, Guid RfqId, string Supplier, bool Recommended, QuoteTerms Terms, LandedCost? Cost,
    decimal? ExtraCostOverCheapest, Score? Score, int DaysLate, DeliveryRecord Record, IReadOnlyList<QuoteProblem> Problems, SourceResponse Source, MarketCheck? Market);
public sealed record DraftResponse(Guid Id, Guid QuoteId, string Supplier, decimal Quantity, Unit Unit, decimal GoodsBeforeVat, decimal Vat, decimal Delivery,
    decimal Total, DateOnly DeliveryDate, string PaymentTerms, DateTimeOffset ValidUntil, DateTimeOffset CreatedAt,
    DecisionKind? Decision, string? DecidedBy, string? Note, Guid? OrderId, DateOnly? DeliveredOn);
public sealed record ComparisonResponse(RequestResponse Request, int NextRound, bool AgentHasWork, IReadOnlyList<RfqResponse> Rfqs, IReadOnlyList<MessageResponse> Messages, IReadOnlyList<OfferResponse> Offers, IReadOnlyList<DraftResponse> Drafts, MarketResponse? Market);
public sealed record AuditResponse(DateTimeOffset OccurredAt, ActorType ActorType, string? Actor, string Action, string EntityType, Guid EntityId, JsonElement Data);
public sealed record AuditExport(RequestResponse Request, IReadOnlyList<AuditResponse> Entries);

public static class PurchaseEndpoints
{
    public static void MapPurchases(this IEndpointRouteBuilder app)
    {
        // Everyone in the contractor sees requests and their status, but no prices.
        var everyone = app.MapGroup("/api/requests").WithTags("Purchases");
        everyone.MapGet("/", async (MowaredDbContext db, CancellationToken ct) =>
            TypedResults.Ok(await Requests(db).Take(200).ToListAsync(ct)));
        everyone.MapGet("/{id:guid}", async (Guid id, MowaredDbContext db, CancellationToken ct) => TypedResults.Ok(await RequestAsync(db, id, ct)));
        everyone.MapPost("/", async (CreatePurchaseRequest body, PurchasingService purchasing, CurrentUser current, MowaredDbContext db, CancellationToken ct) =>
        {
            var r = await purchasing.CreateRequestAsync(current.User, body.SiteId, body.MaterialId, body.Quantity, body.Unit!.Value, body.NeededBy!.Value, ct);
            return TypedResults.Created($"/api/requests/{r.Id}", await RequestAsync(db, r.Id, ct));
        });
        everyone.MapPost("/{id:guid}/delivery", async (Guid id, DeliveryRequest body, PurchasingService purchasing, CurrentUser current, CancellationToken ct) =>
        {
            await purchasing.RecordDeliveryAsync(current.User, id, body.DeliveredOn!.Value, ct);
            return TypedResults.NoContent();
        });

        var buyers = app.MapGroup("/api").WithTags("Purchases").RequireAuthorization(Roles.Buyers);
        buyers.MapPost("/requests/{id:guid}/rfqs", async (Guid id, SendRfqsRequest body, PurchasingService purchasing, CurrentUser current, CancellationToken ct) =>
            TypedResults.Ok(new { sent = (await purchasing.SendRfqsAsync(current.User, id, body.Round, ct)).Count }));
        buyers.MapPost("/rfqs/{id:guid}/quotes", async (Guid id, Guid? messageId, QuoteTerms body, PurchasingService purchasing, CurrentUser current, CancellationToken ct) =>
            TypedResults.Ok(new { quoteId = (await purchasing.RecordQuoteAsync(current.User, id, body, messageId, ct)).Id }));
        // Only fills in the form. Nothing is a quote until someone saves it with the endpoint above.
        buyers.MapPost("/rfqs/{id:guid}/reading", async (Guid id, ReadMessageRequest body, PurchasingService purchasing, QuoteReadingService readings, CurrentUser current, CancellationToken ct) =>
        {
            var message = await purchasing.RecordMessageAsync(current.User, id, body.Message!, ct);
            return TypedResults.Ok(ReadingResponse.From(message.Id, await readings.ReadAsync(current.User, message.Id, ct)));
        }).RequireRateLimiting(Authentication.ReadingLimit);
        // Reads a saved message again, such as the text of a photo, without adding a new one.
        buyers.MapPost("/messages/{id:guid}/reading", async (Guid id, QuoteReadingService readings, CurrentUser current, CancellationToken ct) =>
            TypedResults.Ok(ReadingResponse.From(id, await readings.ReadAsync(current.User, id, ct)))).RequireRateLimiting(Authentication.ReadingLimit);
        // Keeps a message for the agent to read later.
        buyers.MapPost("/rfqs/{id:guid}/messages", async (Guid id, ReadMessageRequest body, PurchasingService purchasing, CurrentUser current, CancellationToken ct) =>
            TypedResults.Ok(new { messageId = (await purchasing.RecordMessageAsync(current.User, id, body.Message!, ct)).Id }));
        buyers.MapPost("/requests/{id:guid}/agent", async (Guid id, PurchasingAgent agent, CurrentUser current, CancellationToken ct) =>
            TypedResults.Ok(new AgentResponse(await agent.RunAsync(current.User, id, ct)))).RequireRateLimiting(Authentication.AgentLimit);
        buyers.MapGet("/requests/{id:guid}/comparison", CompareAsync);
        buyers.MapPost("/requests/{id:guid}/drafts", async (Guid id, DraftRequest body, PurchasingService purchasing, CurrentUser current, CancellationToken ct) =>
            TypedResults.Ok(new { draftId = (await purchasing.DraftAsync(current.User, id, body.QuoteId, ct)).Id }));
        buyers.MapGet("/requests/{id:guid}/audit", ExportAuditAsync);

        app.MapPost("/api/drafts/{id:guid}/decision", async (Guid id, DecideRequest body, ApprovalService approvals, CurrentUser current, CancellationToken ct) =>
                TypedResults.Ok(new { orderId = (await approvals.DecideAsync(current.User, id, body.Kind!.Value, body.Note, ct)).Order?.Id }))
            .WithTags("Purchases").RequireAuthorization(Roles.Managers);
    }

    private static IQueryable<RequestResponse> Requests(MowaredDbContext db, Guid? id = null) =>
        from r in db.MaterialRequests
        where id == null || r.Id == id
        join site in db.Sites on r.SiteId equals site.Id
        join material in db.Materials on r.MaterialId equals material.Id
        join user in db.Users on r.RequestedByUserId equals user.Id
        orderby r.CreatedAt descending
        select new RequestResponse(r.Id, site.Name, material.NameAr, material.NameEn, r.Quantity, r.Unit, r.NeededBy, user.DisplayName, r.CreatedAt,
            db.Deliveries.Any(d => d.RequestId == r.Id) ? RequestStatus.Delivered
            : db.PurchaseOrders.Any(o => o.RequestId == r.Id) ? RequestStatus.Ordered
            : db.PurchaseDrafts.Any(d => d.RequestId == r.Id && !db.Decisions.Any(x => x.DraftId == d.Id)) ? RequestStatus.AwaitingDecision
            : db.Rfqs.Any(q => q.RequestId == r.Id) ? RequestStatus.CollectingQuotes
            : RequestStatus.New);

    private static async Task<RequestResponse> RequestAsync(MowaredDbContext db, Guid id, CancellationToken ct) =>
        await Requests(db, id).SingleOrDefaultAsync(ct) ?? throw new NotFoundException("Request");

    private static async Task<ComparisonResponse> CompareAsync(Guid id, PurchaseStore store, CancellationToken ct)
    {
        var db = store.Db;
        var summary = await RequestAsync(db, id, ct);
        var request = await store.GetRequestAsync(id, ct);
        var ranked = (await store.RankOffersAsync(request, store.Now, ct)).Ranked;
        var progress = await store.ProgressAsync(request, store.Now, ct);
        var texts = await db.SupplierMessages.Where(m => m.RequestId == id).ToDictionaryAsync(m => m.Id, m => m.Text, ct);
        var newer = await store.NewerMessagesAsync(id, ct);
        var files = await InsightEndpoints.FilesOf(db, texts.Keys, ct);
        var unit = await db.Materials.Where(m => m.Id == request.MaterialId).Select(m => m.DefaultUnit).SingleAsync(ct);
        var vatRate = await db.Contractors.Select(c => c.VatRate).SingleAsync(ct);
        var market = await store.MarketAsync(request, store.Now, ct);
        MarketCheck? Check(Quote quote) => market is not null && quote.PriceBeforeVat(unit, vatRate) is { } price
            ? new MarketCheck(price, market.Difference(price), market.IsFar(price)) : null;
        FileResponse? FileOf(Guid? message) => message is { } key ? files.GetValueOrDefault(key) : null;
        var names = await db.Suppliers.ToDictionaryAsync(s => s.Id, s => s.Name, ct);
        var cheapest = ranked.Min(o => o.Cost?.Total);
        var offers = ranked.Select((o, index) => new OfferResponse(o.Offer.Quote.Id, o.Offer.Quote.RfqId, names[o.Offer.SupplierId],
            index == 0 && o.Score is not null, o.Offer.Quote.Terms, o.Cost, o.Cost?.Total - cheapest, o.Score, o.DaysLate, o.Offer.Record, o.Problems,
            new SourceResponse(o.Offer.Quote.RecordedBy == ActorType.Agent, o.Offer.Quote.MessageId is { } m ? texts[m] : null, FileOf(o.Offer.Quote.MessageId),
                newer.GetValueOrDefault(o.Offer.Quote.RfqId)?.Text, FileOf(newer.GetValueOrDefault(o.Offer.Quote.RfqId)?.Id)), Check(o.Offer.Quote))).ToList();
        var messages = progress.Suppliers.Where(s => s.Message is not null)
            .Select(s => new MessageResponse(s.Message!.Id, s.RfqId, s.Message.Text, s.Message.ReceivedAt, s.State, [.. s.Unclear.Select(ReadingResponse.Name)], FileOf(s.Message.Id))).ToList();

        var rfqs = await (
            from rfq in db.Rfqs
            where rfq.RequestId == id
            join supplier in db.Suppliers on rfq.SupplierId equals supplier.Id
            orderby rfq.Round descending, supplier.Name
            select new RfqResponse(rfq.Id, supplier.Name, rfq.Round, rfq.SentAt, db.Quotes.Any(q => q.RfqId == rfq.Id), rfq.IsRenewal)).ToListAsync(ct);

        var drafts = await (
            from draft in db.PurchaseDrafts
            where draft.RequestId == id
            join quote in db.Quotes on draft.QuoteId equals quote.Id
            join rfq in db.Rfqs on quote.RfqId equals rfq.Id
            join supplier in db.Suppliers on rfq.SupplierId equals supplier.Id
            from decision in db.Decisions.Where(d => d.DraftId == draft.Id).DefaultIfEmpty()
            from manager in db.Users.Where(u => u.Id == decision!.DecidedByUserId).DefaultIfEmpty()
            from order in db.PurchaseOrders.Where(o => o.DraftId == draft.Id).DefaultIfEmpty()
            from delivery in db.Deliveries.Where(d => d.OrderId == order!.Id).DefaultIfEmpty()
            orderby draft.CreatedAt descending
            select new DraftResponse(draft.Id, draft.QuoteId, supplier.Name, draft.Quantity, draft.Unit, draft.GoodsBeforeVat, draft.Vat, draft.Delivery,
                draft.Total, draft.DeliveryDate, draft.PaymentTerms, draft.ValidUntil, draft.CreatedAt,
                (DecisionKind?)decision!.Kind, manager!.DisplayName, decision.Note, (Guid?)order!.Id, (DateOnly?)delivery!.DeliveredOn)).ToListAsync(ct);

        return new ComparisonResponse(summary, 1 + rfqs.Select(r => r.Round).DefaultIfEmpty(0).Max(), progress.HasWork, rfqs, messages, offers, drafts, MarketResponse.From(market, unit));
    }

    private static async Task<AuditExport> ExportAuditAsync(Guid id, MowaredDbContext db, CancellationToken ct)
    {
        var request = await RequestAsync(db, id, ct);
        var rows = await (
            from entry in db.AuditEntries
            where entry.RequestId == id
            from user in db.Users.Where(u => u.Id == entry.ActorUserId).DefaultIfEmpty()
            orderby entry.OccurredAt, entry.Id
            select new { entry, Name = user!.DisplayName }).ToListAsync(ct);
        return new AuditExport(request, rows.Select(r => new AuditResponse(r.entry.OccurredAt, r.entry.ActorType, r.Name, r.entry.Action,
            r.entry.EntityType, r.entry.EntityId, JsonSerializer.Deserialize<JsonElement>(r.entry.DataJson))).ToList());
    }
}

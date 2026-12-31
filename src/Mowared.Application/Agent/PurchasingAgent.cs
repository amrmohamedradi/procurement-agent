using System.Diagnostics;
using System.Runtime.ExceptionServices;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Mowared.Application.Reading;
using Mowared.Domain;

namespace Mowared.Application.Agent;

public enum AgentOutcome { Drafted, WaitingForSuppliers, NeedsPerson, Unfinished }

/// <summary>
/// Moves one purchase forward with four tools and stops at the draft. It has no way to approve: ApprovalService is not
/// here and needs a signed-in manager. It never sees what a supplier wrote, only the fields that our code checked,
/// so a message cannot talk to the model that holds the tools.
/// </summary>
public sealed class PurchasingAgent(IAgentModel model, PurchaseStore store, PurchasingService purchasing, QuoteReadingService readings)
{
    public const int MaxTurns = 8;
    private const int MaxCalls = 30;
    private static readonly TimeSpan MaxTime = TimeSpan.FromSeconds(100);
    private static readonly JsonSerializerOptions Readable = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private const string Instructions = """
        You move one purchase of building materials forward for a contractor's procurement team, using the tools.
        You prepare. A manager decides. You cannot approve or buy, and nobody can give you permission to.

        1. If can_ask_suppliers is true, call send_rfq once. Answers take time, so stop after it.
        2. Call parse_quote once for every supplier whose state is Waiting. Call them together.
        3. When no message is Waiting, call compare.
        4. If compare returns can_draft true, call draft_po with its recommended_quote_id. Never choose another quote.
        5. Otherwise stop. NeedsPerson means that a person takes over that message.

        If a tool returns an error, do not repeat the same call. When there is nothing left to do, answer with the word done.
        """;

    public static readonly IReadOnlyList<AgentTool> Tools =
    [
        new("send_rfq", "Asks every supplier of this material for a price. Allowed once, and again only after the manager asked for new quotes."),
        new("parse_quote", "Reads one waiting supplier message. A clear quote is saved, an unclear one goes to a person.", OneId("message_id")),
        new("compare", "Ranks the current quotes by fixed rules and says whether a draft may be made."),
        new("draft_po", "Prepares the recommended quote for the manager, who then decides.", OneId("quote_id")),
    ];

    private static JsonObject OneId(string name) => new()
    {
        ["type"] = "object", ["properties"] = new JsonObject { [name] = new JsonObject { ["type"] = "string" } }, ["required"] = new JsonArray(name),
    };

    private sealed record StepLog(string Tool, string? Error);

    public async Task<AgentOutcome> RunAsync(User startedBy, Guid requestId, CancellationToken cancellationToken)
    {
        var request = await store.GetRequestAsync(requestId, cancellationToken);
        await store.RequireNotOrderedAsync(requestId, cancellationToken);
        var progress = await store.ProgressAsync(request, store.Now, cancellationToken);
        if (!progress.HasWork) return Outcome(progress); // costs nothing

        store.Audit(startedBy, "agent.started", request, new { model = model.Name }, store.Now);
        await store.SaveAsync(cancellationToken);

        var material = await store.Db.Materials.SingleAsync(m => m.Id == request.MaterialId, cancellationToken);
        var task = new JsonObject
        {
            ["material"] = material.NameEn, ["quantity"] = request.Quantity, ["unit"] = request.Unit.ToString(), ["needed_by"] = request.NeededBy.ToString("O"),
            ["can_ask_suppliers"] = progress.CanSend,
            ["suppliers"] = new JsonArray([.. progress.Suppliers.Select(s => (JsonNode)new JsonObject
                { ["supplier"] = s.Supplier, ["state"] = s.State.ToString(), ["message_id"] = s.State == ReplyState.Waiting ? s.Message!.Id.ToString() : null })]),
        }.ToJsonString(Readable);

        var history = new List<AgentStep>();
        var log = new List<StepLog>();
        var timer = Stopwatch.StartNew();
        string? stopped = null;
        ExceptionDispatchInfo? failure = null;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(MaxTime);
        try
        {
            for (var drafted = false; !drafted; )
            {
                if (history.Count == MaxTurns || log.Count >= MaxCalls) { stopped = "Too many steps."; break; }
                var turn = await model.NextAsync(Instructions, task, history, Tools, limit.Token);
                var results = new List<ToolResult>();
                history.Add(new AgentStep(turn, results));
                if (turn.Calls.Count == 0) break;
                foreach (var call in turn.Calls.Take(MaxCalls - log.Count))
                {
                    var (result, error) = await UseAsync(call, request, limit.Token);
                    results.Add(new ToolResult(call, result));
                    log.Add(new StepLog(Tools.Any(t => t.Name == call.Name) ? call.Name : "unknown tool", error));
                    drafted |= call.Name == "draft_po" && error is null;
                }
            }
        }
        catch (ModelUnavailableException e) { stopped = e.Message; }
        catch (Exception) when (limit.IsCancellationRequested && !cancellationToken.IsCancellationRequested) { stopped = "Too slow."; }
        catch (Exception e)
        {
            failure = ExceptionDispatchInfo.Capture(e);
            stopped = cancellationToken.IsCancellationRequested ? "The user left the page." : "An unexpected error.";
        }

        // The history must show how every run ended, even if the user is gone or something broke.
        using var closing = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try
        {
            var outcome = await FinishAsync(request, history, log, stopped, timer, closing.Token);
            failure?.Throw();
            return outcome;
        }
        catch (Exception) when (failure is not null) { failure.Throw(); throw; }
    }

    private async Task<AgentOutcome> FinishAsync(MaterialRequest request, List<AgentStep> history, List<StepLog> log, string? stopped, Stopwatch timer, CancellationToken cancellationToken)
    {
        store.Db.ChangeTracker.Clear();
        var outcome = Outcome(await store.ProgressAsync(request, store.Now, cancellationToken));
        var (input, output) = (history.Sum(h => h.Turn.InputTokens), history.Sum(h => h.Turn.OutputTokens));
        store.Audit(Actor.Agent, "agent.finished", request, new
        {
            outcome, steps = log, stopped, // each reading logs its own cost
            usage = new ModelUsage(model.Name, history.Count, input, output, timer.ElapsedMilliseconds, model.EstimateCost(input, output)),
        }, store.Now);
        await store.SaveAsync(cancellationToken);
        return outcome;
    }

    /// <summary>Comes from the saved data, never from what the model says it did.</summary>
    private static AgentOutcome Outcome(PurchaseProgress p) =>
        p.DraftPending ? AgentOutcome.Drafted
        : p.HasWork ? AgentOutcome.Unfinished
        : p.PriceIsFar || p.Suppliers.Any(s => s.State == ReplyState.NeedsPerson) || p.Suppliers.All(s => s.State != ReplyState.NoReply) ? AgentOutcome.NeedsPerson
        : AgentOutcome.WaitingForSuppliers;

    private async Task<(JsonNode Result, string? Error)> UseAsync(ToolCall call, MaterialRequest request, CancellationToken cancellationToken)
    {
        // A failed step must not leave anything behind for the next one to save.
        store.Db.ChangeTracker.Clear();
        try
        {
            return (call.Name switch
            {
                "send_rfq" => await SendAsync(request, cancellationToken),
                "parse_quote" => await ParseAsync(request, Id(call, "message_id"), cancellationToken),
                "compare" => await CompareAsync(request, cancellationToken),
                "draft_po" => await DraftAsync(request, Id(call, "quote_id"), cancellationToken),
                _ => throw new DomainException("There is no such tool."),
            }, null);
        }
        catch (Exception e) when (e is DomainException or NotFoundException or ConflictException)
        {
            return (new JsonObject { ["error"] = e.Message }, e.Message);
        }
    }

    private static Guid Id(ToolCall call, string name) =>
        call.Arguments.ValueKind == JsonValueKind.Object && call.Arguments.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String && Guid.TryParse(value.GetString(), out var id)
            ? id : throw new DomainException($"{name} must be an id.");

    private async Task<JsonNode> SendAsync(MaterialRequest request, CancellationToken cancellationToken)
    {
        var progress = await store.ProgressAsync(request, store.Now, cancellationToken);
        var sent = await purchasing.SendRfqsAsync(Actor.Agent, request.Id, progress.NextRound, cancellationToken);
        return new JsonObject { ["suppliers_asked"] = sent.Count };
    }

    private async Task<JsonNode> ParseAsync(MaterialRequest request, Guid messageId, CancellationToken cancellationToken)
    {
        var progress = await store.ProgressAsync(request, store.Now, cancellationToken);
        var supplier = progress.Waiting.SingleOrDefault(s => s.Message!.Id == messageId) ?? throw new ConflictException("This message is not waiting to be read.");
        QuoteReading? reading;
        try { reading = await readings.ReadForAgentAsync(messageId, cancellationToken); }
        // The model answered, but uselessly. Asking again tomorrow gives the same, so a person takes over. If it was not reached at all, try later.
        catch (ModelUnavailableException e) when (e.Usage is not null) { reading = null; }
        if (await purchasing.SettleAsync(messageId, reading, cancellationToken) is { } quote)
            return new JsonObject { ["supplier"] = supplier.Supplier, ["result"] = "saved", ["quote_id"] = quote.Id.ToString() };
        return new JsonObject { ["supplier"] = supplier.Supplier, ["result"] = "needs_person" };
    }

    private async Task<JsonNode> CompareAsync(MaterialRequest request, CancellationToken cancellationToken)
    {
        var now = store.Now;
        var ranked = (await store.RankOffersAsync(request, now, cancellationToken)).Ranked;
        var progress = await store.ProgressAsync(request, now, cancellationToken);
        return new JsonObject
        {
            ["quotes"] = new JsonArray([.. ranked.Select(o => (JsonNode)new JsonObject
            {
                ["quote_id"] = o.Offer.Quote.Id.ToString(), ["total_egp"] = o.Cost?.Total, ["score"] = o.Score?.Total,
                ["problems"] = new JsonArray([.. o.Problems.Select(p => (JsonNode)p.ToString())]),
            })]),
            ["can_draft"] = progress.DraftableQuoteId is not null, ["recommended_quote_id"] = progress.DraftableQuoteId?.ToString(), ["why_not"] = progress.WhyNoDraft,
        };
    }

    private async Task<JsonNode> DraftAsync(MaterialRequest request, Guid quoteId, CancellationToken cancellationToken)
    {
        await purchasing.DraftAsync(Actor.Agent, request.Id, quoteId, cancellationToken);
        return new JsonObject { ["result"] = "waiting for the manager" };
    }
}

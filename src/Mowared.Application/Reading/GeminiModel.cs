using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;
using Mowared.Application.Agent;

namespace Mowared.Application.Reading;

public sealed class GeminiOptions
{
    public string? ApiKey { get; set; }
    public string Model { get; set; } = "";
    /// <summary>The browser tests point this at a stand-in.</summary>
    public string Endpoint { get; set; } = "https://generativelanguage.googleapis.com";
    /// <summary>Paid-tier USD per million tokens. We use the free tier and log what it would have cost.</summary>
    public decimal InputPrice { get; set; }
    public decimal OutputPrice { get; set; }
}

public sealed class GeminiModel(HttpClient http, GeminiOptions options) : ITextModel, IAgentModel, IFileModel
{
    /// <summary>"Busy" comes back at once, so it is worth a third try. Silence costs the full timeout, so it gets two.</summary>
    private const int Attempts = 3, SilentAttempts = 2;

    public string Name => options.Model;

    public decimal EstimateCost(int inputTokens, int outputTokens) =>
        (inputTokens * options.InputPrice + outputTokens * options.OutputPrice) / 1_000_000m;

    public async Task<ModelReply> AskAsync(string instructions, string message, JsonNode schema, CancellationToken cancellationToken)
    {
        var reply = await SendAsync(new JsonObject
        {
            ["systemInstruction"] = Text(instructions),
            ["contents"] = new JsonArray(Text(message, "user")),
            ["generationConfig"] = new JsonObject
            {
                ["responseMimeType"] = "application/json", ["responseJsonSchema"] = schema.DeepClone(), ["temperature"] = 0, ["maxOutputTokens"] = 2000,
            },
        }, cancellationToken);
        return Reply(reply);
    }

    public async Task<ModelReply> LookAsync(string instructions, byte[] content, string contentType, CancellationToken cancellationToken) =>
        Reply(await SendAsync(new JsonObject
        {
            ["systemInstruction"] = Text(instructions),
            ["contents"] = new JsonArray(new JsonObject
            {
                ["role"] = "user",
                ["parts"] = new JsonArray(new JsonObject { ["inlineData"] = new JsonObject { ["mimeType"] = contentType, ["data"] = Convert.ToBase64String(content) } }),
            }),
            ["generationConfig"] = new JsonObject { ["temperature"] = 0, ["maxOutputTokens"] = 4000 },
        }, cancellationToken));

    private static ModelReply Reply(JsonElement reply)
    {
        // A blocked or empty answer has no parts.
        var text = string.Concat(Parts(reply).Select(p => p.TryGetProperty("text", out var t) ? t.GetString() : ""));
        var complete = reply.TryGetProperty("candidates", out var candidates) && candidates.GetArrayLength() > 0
            && candidates[0].TryGetProperty("finishReason", out var reason) && reason.GetString() == "STOP";
        return new ModelReply(text, Input(reply), Output(reply), complete);
    }

    public async Task<AgentTurn> NextAsync(string instructions, string task, IReadOnlyList<AgentStep> history, IReadOnlyList<AgentTool> tools, CancellationToken cancellationToken)
    {
        var contents = new JsonArray(Text(task, "user"));
        foreach (var step in history)
        {
            contents.Add(step.Turn.Raw.DeepClone());
            contents.Add(new JsonObject { ["role"] = "user", ["parts"] = new JsonArray([.. step.Results.Select(r =>
            {
                var response = new JsonObject { ["name"] = r.Call.Name, ["response"] = r.Result.DeepClone() };
                if (r.Call.Id is { } id) response["id"] = id;
                return (JsonNode)new JsonObject { ["functionResponse"] = response };
            })]) });
        }
        var reply = await SendAsync(new JsonObject
        {
            ["systemInstruction"] = Text(instructions),
            ["contents"] = contents,
            ["tools"] = new JsonArray(new JsonObject { ["functionDeclarations"] = new JsonArray([.. tools.Select(t =>
            {
                var tool = new JsonObject { ["name"] = t.Name, ["description"] = t.Description };
                if (t.Parameters is not null) tool["parameters"] = t.Parameters.DeepClone();
                return (JsonNode)tool;
            })]) }),
            ["generationConfig"] = new JsonObject { ["temperature"] = 0, ["maxOutputTokens"] = 2000 },
        }, cancellationToken);
        var parts = Parts(reply).ToList();
        if (parts.Count == 0) throw new ModelUnavailableException("Gemini gave an empty answer.");
        var calls = parts.Where(p => p.TryGetProperty("functionCall", out _)).Select(p => p.GetProperty("functionCall")).Select(c => new ToolCall(
            c.TryGetProperty("id", out var id) ? id.GetString() : null,
            c.TryGetProperty("name", out var name) ? name.GetString() ?? "" : "",
            c.TryGetProperty("args", out var arguments) ? arguments : default)).ToList();
        return new AgentTurn(calls, JsonNode.Parse(reply.GetProperty("candidates")[0].GetProperty("content").GetRawText())!, Input(reply), Output(reply));
    }

    private async Task<JsonElement> SendAsync(JsonObject body, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.ApiKey)) throw new ModelUnavailableException("No Gemini key is configured.");
        for (var attempt = 1; ; attempt++)
        {
            HttpStatusCode? status = null;
            Exception? failure = null;
            try
            {
                // The key goes in a header, because addresses end up in logs.
                using var request = new HttpRequestMessage(HttpMethod.Post,
                    $"{options.Endpoint}/v1beta/models/{Uri.EscapeDataString(options.Model)}:generateContent") { Content = JsonContent.Create(body) };
                request.Headers.Add("x-goog-api-key", options.ApiKey);
                using var response = await http.SendAsync(request, cancellationToken);
                status = response.StatusCode;
                if (response.IsSuccessStatusCode) return await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken);
            }
            catch (Exception e) when (e is HttpRequestException or JsonException || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested))
            {
                failure = e;
            }
            var worthRetrying = status is null or HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError;
            if (!worthRetrying || attempt >= (status is null ? SilentAttempts : Attempts)) throw new ModelUnavailableException($"Gemini did not answer ({(status is { } s ? (int)s : "no response")}).", failure);
            await Task.Delay(TimeSpan.FromSeconds(attempt == 1 ? 1 : 4), cancellationToken);
        }
    }

    private static JsonObject Text(string text, string? role = null)
    {
        var content = new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = text }) };
        if (role is not null) content["role"] = role;
        return content;
    }

    private static IEnumerable<JsonElement> Parts(JsonElement reply) =>
        reply.TryGetProperty("candidates", out var candidates) && candidates.GetArrayLength() > 0
        && candidates[0].TryGetProperty("content", out var content) && content.TryGetProperty("parts", out var parts) ? parts.EnumerateArray() : [];

    private static int Input(JsonElement reply) => Tokens(reply, "promptTokenCount");
    private static int Output(JsonElement reply) => Tokens(reply, "candidatesTokenCount") + Tokens(reply, "thoughtsTokenCount");
    private static int Tokens(JsonElement reply, string name) =>
        reply.TryGetProperty("usageMetadata", out var usage) && usage.TryGetProperty(name, out var count) ? count.GetInt32() : 0;
}

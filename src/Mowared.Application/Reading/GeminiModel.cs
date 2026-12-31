using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Nodes;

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

public sealed class GeminiModel(HttpClient http, GeminiOptions options) : ITextModel
{
    private const int Attempts = 2;

    public string Name => options.Model;

    public decimal EstimateCost(int inputTokens, int outputTokens) =>
        (inputTokens * options.InputPrice + outputTokens * options.OutputPrice) / 1_000_000m;

    public async Task<ModelReply> AskAsync(string instructions, string message, JsonNode schema, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(options.ApiKey)) throw new ModelUnavailableException("No Gemini key is configured.");
        var body = new JsonObject
        {
            ["systemInstruction"] = new JsonObject { ["parts"] = new JsonArray(new JsonObject { ["text"] = instructions }) },
            ["contents"] = new JsonArray(new JsonObject { ["role"] = "user", ["parts"] = new JsonArray(new JsonObject { ["text"] = message }) }),
            ["generationConfig"] = new JsonObject
            {
                ["responseMimeType"] = "application/json", ["responseJsonSchema"] = schema.DeepClone(), ["temperature"] = 0, ["maxOutputTokens"] = 2000,
            },
        };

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
                if (response.IsSuccessStatusCode) return Parse(await response.Content.ReadFromJsonAsync<JsonElement>(cancellationToken));
            }
            catch (Exception e) when (e is HttpRequestException or JsonException || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested))
            {
                failure = e;
            }
            var worthRetrying = status is null or HttpStatusCode.TooManyRequests or >= HttpStatusCode.InternalServerError;
            if (!worthRetrying || attempt == Attempts) throw new ModelUnavailableException($"Gemini did not answer ({(status is { } s ? (int)s : "no response")}).", failure);
            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
        }
    }

    private static ModelReply Parse(JsonElement reply)
    {
        // A blocked or empty answer has no candidates or no parts.
        var text = reply.TryGetProperty("candidates", out var candidates) && candidates.GetArrayLength() > 0
            && candidates[0].TryGetProperty("content", out var content) && content.TryGetProperty("parts", out var parts)
                ? string.Concat(parts.EnumerateArray().Select(p => p.TryGetProperty("text", out var t) ? t.GetString() : "")) : "";
        int Tokens(string name) => reply.TryGetProperty("usageMetadata", out var usage) && usage.TryGetProperty(name, out var count) ? count.GetInt32() : 0;
        return new ModelReply(text, Tokens("promptTokenCount"), Tokens("candidatesTokenCount") + Tokens("thoughtsTokenCount"));
    }
}

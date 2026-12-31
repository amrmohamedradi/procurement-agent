using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Mowared.Application.Reading;

namespace Mowared.Reading.Tests;

public sealed class GeminiModelTests
{
    private const string Good = """
        {"candidates":[{"content":{"parts":[{"text":"{\"a\":"},{"text":"1}"}]}}],"usageMetadata":{"promptTokenCount":700,"candidatesTokenCount":300,"thoughtsTokenCount":20}}
        """;

    private sealed class Server(params (HttpStatusCode Status, string Body)[] replies) : HttpMessageHandler
    {
        public List<(Uri Address, string Key, JsonNode Body)> Calls { get; } = [];
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var reply = replies[Math.Min(Calls.Count, replies.Length - 1)];
            Calls.Add((request.RequestUri!, request.Headers.GetValues("x-goog-api-key").Single(), JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!));
            return new HttpResponseMessage(reply.Status) { Content = new StringContent(reply.Body, Encoding.UTF8, "application/json") };
        }
    }

    private static Task<ModelReply> Ask(Server server, string? key = "secret-key") =>
        new GeminiModel(new HttpClient(server), new GeminiOptions { ApiKey = key, Model = "m", InputPrice = 0.3m, OutputPrice = 2.5m })
            .AskAsync("rules", "message", new JsonObject { ["type"] = "object" }, CancellationToken.None);

    [Fact]
    public async Task Sends_rules_and_message_apart_and_the_key_only_in_a_header()
    {
        var server = new Server((HttpStatusCode.OK, Good));
        Assert.Equal(new ModelReply("""{"a":1}""", 700, 320), await Ask(server));
        var (address, key, body) = server.Calls.Single();
        Assert.Equal("secret-key", key);
        Assert.DoesNotContain("secret-key", address + body.ToJsonString());
        Assert.Equal("rules", (string?)body["systemInstruction"]!["parts"]![0]!["text"]);
        Assert.Equal("message", (string?)body["contents"]![0]!["parts"]![0]!["text"]);
        Assert.Null(body["tools"]);
    }

    [Fact]
    public async Task A_busy_server_is_asked_once_more()
    {
        var server = new Server((HttpStatusCode.TooManyRequests, "{}"), (HttpStatusCode.OK, Good));
        await Ask(server);
        Assert.Equal(2, server.Calls.Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.ServiceUnavailable, 2)]
    [InlineData(HttpStatusCode.Forbidden, 1)] // a wrong key does not get better by asking again
    public async Task Then_it_gives_up(HttpStatusCode status, int calls)
    {
        var server = new Server((status, "{}"));
        await Assert.ThrowsAsync<ModelUnavailableException>(() => Ask(server));
        Assert.Equal(calls, server.Calls.Count);
    }

    [Fact]
    public async Task Without_a_key_nothing_is_sent()
    {
        var server = new Server((HttpStatusCode.OK, Good));
        await Assert.ThrowsAsync<ModelUnavailableException>(() => Ask(server, key: null));
        Assert.Empty(server.Calls);
    }

    [Fact]
    public async Task A_blocked_answer_is_empty_text_and_the_reader_refuses_it() =>
        Assert.Equal("", (await Ask(new Server((HttpStatusCode.OK, """{"promptFeedback":{"blockReason":"OTHER"}}""")))).Text);

    [Fact]
    public void Cost_uses_the_paid_price_per_million_tokens() =>
        Assert.Equal(0.00101m, new GeminiModel(new HttpClient(), new GeminiOptions { InputPrice = 0.3m, OutputPrice = 2.5m }).EstimateCost(700, 320));
}

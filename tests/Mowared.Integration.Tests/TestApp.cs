using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Mowared.Application.Agent;
using Mowared.Application.Reading;

namespace Mowared.Integration.Tests;

public sealed class TestClock : TimeProvider
{
    public static readonly DateTimeOffset Start = new(2027, 1, 10, 9, 0, 0, TimeSpan.Zero);
    public DateTimeOffset Now { get; set; } = Start;
    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>The real API on the test database, with a clock that tests can move.</summary>
/// <summary>Answers with whatever the test put in Answer. Null means the service is down.</summary>
public sealed class FakeModel : ITextModel, IFileModel
{
    /// <summary>The text "seen" in any file. Null means that nothing could be read.</summary>
    public string? Seen { get; set; }
    public int Looks { get; private set; }
    public Task<ModelReply> LookAsync(string instructions, byte[] content, string contentType, CancellationToken cancellationToken)
    {
        Looks++;
        return Seen is null ? throw new ModelUnavailableException("The fake is off.") : Task.FromResult(new ModelReply(Seen, 900, 200));
    }

    public string? Answer { set => Reply = _ => value; }
    public Func<string, string?> Reply { get; set; } = _ => null;
    public int Calls { get; private set; }
    public string Name => "fake";
    public decimal EstimateCost(int inputTokens, int outputTokens) => 0.001m;
    public Task<ModelReply> AskAsync(string instructions, string message, JsonNode schema, CancellationToken cancellationToken)
    {
        Calls++;
        return Reply(message) is not { } answer ? throw new ModelUnavailableException("The fake is off.") : Task.FromResult(new ModelReply(answer, 700, 300));
    }
}

/// <summary>Plays the model that chooses tools. Each test decides how it behaves, well or badly.</summary>
public sealed class FakeAgent : IAgentModel
{
    public Func<string, IReadOnlyList<AgentStep>, IEnumerable<(string Tool, object Arguments)>> Play { get; set; } = (_, _) => [];
    public int Calls { get; set; }
    /// <summary>Everything the model was shown.</summary>
    public string Seen { get; set; } = "";
    public string Name => "fake-agent";
    public decimal EstimateCost(int inputTokens, int outputTokens) => 0.001m;

    public Task<AgentTurn> NextAsync(string instructions, string task, IReadOnlyList<AgentStep> history, IReadOnlyList<AgentTool> tools, CancellationToken cancellationToken)
    {
        Calls++;
        Seen += instructions + task + string.Concat(history.SelectMany(h => h.Results).Select(r => r.Result.ToJsonString(new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping })));
        var calls = Play(task, history).Select(c => new ToolCall(null, c.Tool, JsonSerializer.SerializeToElement(c.Arguments))).ToList();
        return Task.FromResult(new AgentTurn(calls, new JsonObject(), 100, 20));
    }
}

public sealed class TestApp(DatabaseFixture fixture, int signInAttempts = 100_000, int readings = 100_000, string? connection = null) : WebApplicationFactory<Program>
{
    public TestClock Clock { get; } = new();
    public FakeModel Model { get; } = new();
    public FakeAgent Agent { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder host) => host
        .UseEnvironment("Testing")
        .UseSetting("ConnectionStrings:App", connection ?? fixture.AppConnection)
        .UseSetting("SignIn:AttemptsPerMinute", signInAttempts.ToString())
        .UseSetting("Gemini:ReadingsPerMinute", readings.ToString())
        .UseSetting("Renewals:EveryMinutes", "0") // tests start it themselves
        .UseSetting("Gemini:AgentRunsPerMinute", readings.ToString())
        .ConfigureLogging(logging => logging.ClearProviders()) // expected errors would fill the Windows event log
        .ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Clock);
            services.AddSingleton<IAgentModel>(Agent);
            services.AddSingleton<ITextModel>(Model); // tests never call Google
            services.AddSingleton<IFileModel>(Model);
            // Some tests jump forward by days and are not about session length.
            services.PostConfigureAll<CookieAuthenticationOptions>(o => o.ExpireTimeSpan = TimeSpan.FromDays(365));
        });
}

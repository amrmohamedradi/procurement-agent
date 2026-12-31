using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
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
public sealed class FakeModel : ITextModel
{
    public string? Answer { get; set; }
    public int Calls { get; private set; }
    public string Name => "fake";
    public decimal EstimateCost(int inputTokens, int outputTokens) => 0.001m;
    public Task<ModelReply> AskAsync(string instructions, string message, JsonNode schema, CancellationToken cancellationToken)
    {
        Calls++;
        return Answer is null ? throw new ModelUnavailableException("The fake is off.") : Task.FromResult(new ModelReply(Answer, 700, 300));
    }
}

public sealed class TestApp(DatabaseFixture fixture, int signInAttempts = 100_000, int readings = 100_000, string? connection = null) : WebApplicationFactory<Program>
{
    public TestClock Clock { get; } = new();
    public FakeModel Model { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder host) => host
        .UseEnvironment("Testing")
        .UseSetting("ConnectionStrings:App", connection ?? fixture.AppConnection)
        .UseSetting("SignIn:AttemptsPerMinute", signInAttempts.ToString())
        .UseSetting("Gemini:ReadingsPerMinute", readings.ToString())
        .ConfigureLogging(logging => logging.ClearProviders()) // expected errors would fill the Windows event log
        .ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Clock);
            services.AddSingleton<ITextModel>(Model); // tests never call Google
            // Some tests jump forward by days and are not about session length.
            services.PostConfigureAll<CookieAuthenticationOptions>(o => o.ExpireTimeSpan = TimeSpan.FromDays(365));
        });
}

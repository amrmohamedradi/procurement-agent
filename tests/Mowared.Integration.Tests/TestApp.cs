using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace Mowared.Integration.Tests;

public sealed class TestClock : TimeProvider
{
    public static readonly DateTimeOffset Start = new(2027, 1, 10, 9, 0, 0, TimeSpan.Zero);
    public DateTimeOffset Now { get; set; } = Start;
    public override DateTimeOffset GetUtcNow() => Now;
}

/// <summary>The real API on the test database, with a clock that tests can move.</summary>
public sealed class TestApp(DatabaseFixture fixture, int signInAttempts = 100_000, string? connection = null) : WebApplicationFactory<Program>
{
    public TestClock Clock { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder host) => host
        .UseEnvironment("Testing")
        .UseSetting("ConnectionStrings:App", connection ?? fixture.AppConnection)
        .UseSetting("SignIn:AttemptsPerMinute", signInAttempts.ToString())
        .ConfigureLogging(logging => logging.ClearProviders()) // expected errors would fill the Windows event log
        .ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Clock);
            // Some tests jump forward by days and are not about session length.
            services.PostConfigureAll<CookieAuthenticationOptions>(o => o.ExpireTimeSpan = TimeSpan.FromDays(365));
        });
}

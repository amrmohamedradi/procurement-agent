using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Mowared.Domain;

namespace Mowared.Integration.Tests;

[Collection("database")]
public sealed class ApiTests(DatabaseFixture fixture)
{
    private const string Password = "correct-horse-battery";
    private static readonly string Hash = new PasswordHasher<User>().HashPassword(null!, Password);

    private readonly WebApplicationFactory<Program> _app = fixture.App;

    private static HttpClient Client(WebApplicationFactory<Program> app) =>
        app.CreateClient(new() { BaseAddress = new Uri("https://localhost"), AllowAutoRedirect = false });

    private sealed record Team(Guid ContractorId, User Engineer, User Officer, User Manager);
    private sealed record DemoBody(string? Password);
    private sealed record UserBody(Guid Id, string Email, string DisplayName, string Role, bool IsActive);

    private async Task<Team> CreateTeam()
    {
        var contractor = new Contractor("Test");
        User Person(UserRole role)
        {
            var user = new User(contractor.Id, $"{role}-{contractor.Id}@example.test", role.ToString(), role);
            user.SetPasswordHash(Hash);
            return user;
        }
        var team = new Team(contractor.Id, Person(UserRole.SiteEngineer), Person(UserRole.ProcurementOfficer), Person(UserRole.Manager));
        await using var db = fixture.OpenAsOwner(contractor.Id);
        db.AddRange(contractor, team.Engineer, team.Officer, team.Manager);
        await db.SaveChangesAsync();
        return team;
    }

    /// <summary>A client that keeps sending one captured cookie, as a thief would.</summary>
    private async Task<HttpClient> WithStolenCookie(User user)
    {
        var response = await SignIn(Client(_app), user.Email);
        var client = _app.CreateClient(new() { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        client.DefaultRequestHeaders.Add("Cookie", response.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);
        return client;
    }

    [Fact]
    public async Task Copied_cookie_stops_working_after_sign_out()
    {
        var team = await CreateTeam();
        var thief = await WithStolenCookie(team.Manager);
        // Sign out using the same session.
        Assert.Equal(HttpStatusCode.NoContent, (await thief.PostAsync("/api/auth/sign-out", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await thief.GetAsync("/api/users")).StatusCode);
    }

    [Fact]
    public async Task Password_change_ends_open_sessions()
    {
        var team = await CreateTeam();
        var client = await SignedIn(team.Officer);
        await using (var db = fixture.OpenAsOwner(team.ContractorId))
        {
            (await db.Users.SingleAsync(u => u.Id == team.Officer.Id)).SetPasswordHash(Hash);
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Two_managers_cannot_deactivate_each_other()
    {
        var team = await CreateTeam();
        var second = new User(team.ContractorId, $"m2-{team.ContractorId}@example.test", "Second", UserRole.Manager);
        second.SetPasswordHash(Hash);
        await using var db = fixture.OpenAsOwner(team.ContractorId);
        db.Add(second);
        await db.SaveChangesAsync();
        var (a, b) = (await SignedIn(team.Manager), await SignedIn(second));

        // Hold both rows so that both requests pass the session check and then wait together.
        Task<HttpResponseMessage>[] attempts;
        await using (var hold = await db.Database.BeginTransactionAsync())
        {
            await db.Database.ExecuteSqlAsync($"SELECT 1 FROM users WHERE contractor_id = {team.ContractorId} FOR UPDATE");
            attempts = [a.PostAsync($"/api/users/{second.Id}/deactivate", null), b.PostAsync($"/api/users/{team.Manager.Id}/deactivate", null)];
            await Task.Delay(700);
            Assert.DoesNotContain(attempts, t => t.IsCompleted);
            await hold.CommitAsync();
        }

        var statuses = (await Task.WhenAll(attempts)).Select(r => r.StatusCode).Order().ToArray();
        Assert.Equal([HttpStatusCode.NoContent, HttpStatusCode.Unauthorized], statuses);
        Assert.Equal(1, await db.Users.CountAsync(u => u.Role == UserRole.Manager && u.IsActive));
    }

    private static Task<HttpResponseMessage> SignIn(HttpClient client, string email, string password = Password) =>
        client.PostAsJsonAsync("/api/auth/sign-in", new { email, password });

    private async Task<HttpClient> SignedIn(User user)
    {
        var client = Client(_app);
        Assert.Equal(HttpStatusCode.OK, (await SignIn(client, user.Email)).StatusCode);
        return client;
    }

    private static object NewUser(string email, object? role = null, string password = Password) =>
        new { email, displayName = "New", role = role ?? "SiteEngineer", password };

    [Fact]
    public async Task Sign_in_sets_a_protected_cookie_and_sign_out_ends_it()
    {
        var team = await CreateTeam();
        var client = Client(_app);
        var response = await SignIn(client, $"  {team.Officer.Email.ToUpperInvariant()} ");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var cookie = Assert.Single(response.Headers.GetValues("Set-Cookie")).ToLowerInvariant();
        Assert.Contains("httponly", cookie);
        Assert.Contains("secure", cookie);
        Assert.Contains("samesite=strict", cookie);

        var me = await client.GetFromJsonAsync<UserBody>("/api/auth/me");
        Assert.Equal((team.Officer.Id, "ProcurementOfficer"), (me!.Id, me.Role));

        Assert.Equal(HttpStatusCode.NoContent, (await client.PostAsync("/api/auth/sign-out", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Restarting_the_app_keeps_people_signed_in()
    {
        var team = await CreateTeam();
        var cookie = (await SignIn(Client(_app), team.Officer.Email)).Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        await using (var db = fixture.OpenAsOwner()) Assert.NotEmpty(await db.DataProtectionKeys.ToListAsync());

        await using var restarted = new TestApp(fixture);
        var client = restarted.CreateClient(new() { BaseAddress = new Uri("https://localhost"), HandleCookies = false });
        client.DefaultRequestHeaders.Add("Cookie", cookie);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Public_demo_shows_its_password_and_visitors_cannot_lock_each_other_out()
    {
        Assert.Null((await Client(_app).GetFromJsonAsync<DemoBody>("/api/auth/demo"))!.Password);

        var team = await CreateTeam();
        await using var demo = _app.WithWebHostBuilder(host => host.UseSetting("PublicDemo", "true").UseSetting("DemoPassword", Password));
        var (first, second) = (Client(demo), Client(demo));
        Assert.Equal(Password, (await first.GetFromJsonAsync<DemoBody>("/api/auth/demo"))!.Password);
        foreach (var visitor in new[] { first, second })
            Assert.Equal(HttpStatusCode.OK, (await SignIn(visitor, team.Manager.Email)).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await first.PostAsync($"/api/users/{team.Officer.Id}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await first.PostAsJsonAsync("/api/users", NewUser("x@example.test"))).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await first.PostAsync("/api/auth/sign-out", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await first.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await second.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async Task Wrong_password_and_unknown_email_look_the_same()
    {
        var team = await CreateTeam();
        var client = Client(_app);
        var wrong = await SignIn(client, team.Manager.Email, "wrong-password-1");
        var unknown = await SignIn(client, "nobody@example.test");
        Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized), (wrong.StatusCode, unknown.StatusCode));
        Assert.Equal(await Detail(wrong), await Detail(unknown));
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsJsonAsync("/api/auth/sign-in", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(client, "a\0b@example.test")).StatusCode);

        static async Task<string?> Detail(HttpResponseMessage r) =>
            (await r.Content.ReadFromJsonAsync<Microsoft.AspNetCore.Mvc.ProblemDetails>())!.Detail;
    }

    [Theory]
    [InlineData("/api/auth/me")]
    [InlineData("/api/users")]
    public async Task Without_sign_in_nothing_is_served(string path) =>
        Assert.Equal(HttpStatusCode.Unauthorized, (await Client(_app).GetAsync(path)).StatusCode);

    [Fact]
    public async Task Only_a_manager_manages_users()
    {
        var team = await CreateTeam();
        foreach (var user in new[] { team.Engineer, team.Officer })
        {
            var client = await SignedIn(user);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/users")).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync("/api/users", NewUser("x@example.test", "Manager"))).StatusCode);
        }
    }

    [Fact]
    public async Task Manager_sees_and_changes_only_their_own_team()
    {
        var (mine, theirs) = (await CreateTeam(), await CreateTeam());
        var client = await SignedIn(mine.Manager);
        var users = await client.GetFromJsonAsync<List<UserBody>>("/api/users");
        Assert.Equal(3, users!.Count);
        Assert.DoesNotContain(users, u => u.Id == theirs.Manager.Id);
        Assert.Equal(HttpStatusCode.NotFound, (await client.PostAsync($"/api/users/{theirs.Manager.Id}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SignIn(Client(_app), theirs.Manager.Email)).StatusCode);
    }

    [Fact]
    public async Task Created_user_can_sign_in_and_the_action_is_audited()
    {
        var team = await CreateTeam();
        var client = await SignedIn(team.Manager);
        var email = $"new-{Guid.NewGuid()}@example.test";
        var created = await client.PostAsJsonAsync("/api/users", NewUser(email));
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.DoesNotContain("password", await created.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(HttpStatusCode.Conflict, (await client.PostAsJsonAsync("/api/users", NewUser(email))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SignIn(Client(_app), email)).StatusCode);

        await using var db = fixture.Open(team.ContractorId);
        var entry = await db.AuditEntries.SingleAsync();
        Assert.Equal(("user.created", team.Manager.Id), (entry.Action, entry.ActorUserId!.Value));
        Assert.DoesNotContain("password", entry.DataJson, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Invalid_users_are_rejected()
    {
        var client = await SignedIn((await CreateTeam()).Manager);
        foreach (var body in new[] { NewUser("not-an-email"), NewUser("a@example.test", password: "short"), NewUser("a@example.test", "Agent"), NewUser("a@example.test", 2), NewUser("a@example.test\0"), new { displayName = "a\0b", email = "a@example.test", role = "Manager", password = Password }, new { } })
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/users", body)).StatusCode);
    }

    [Fact]
    public async Task Deactivation_ends_an_open_session_immediately()
    {
        var team = await CreateTeam();
        var (manager, officer) = (await SignedIn(team.Manager), await SignedIn(team.Officer));
        Assert.Equal(HttpStatusCode.OK, (await officer.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await manager.PostAsync($"/api/users/{team.Officer.Id}/deactivate", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await officer.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await SignIn(Client(_app), team.Officer.Email)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await manager.PostAsync($"/api/users/{team.Manager.Id}/deactivate", null)).StatusCode);
    }

    [Fact]
    public async Task Sign_in_attempts_are_limited()
    {
        await using var app = new TestApp(fixture, signInAttempts: 2);
        var client = Client(app);
        await SignIn(client, "a@example.test");
        await SignIn(client, "a@example.test");
        Assert.Equal(HttpStatusCode.TooManyRequests, (await SignIn(client, "a@example.test")).StatusCode);
    }

    [Fact]
    public async Task Stopped_database_gives_a_clear_503()
    {
        await using var app = new TestApp(fixture, connection: "Host=127.0.0.1;Port=1;Database=x;Username=x;Password=x;Timeout=2");
        var response = await SignIn(Client(app), "a@example.test");
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Contains("database is not available", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Health_is_public() =>
        Assert.Equal(HttpStatusCode.OK, (await Client(_app).GetAsync("/health")).StatusCode);
}

using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Mowared.Api;
using Mowared.Domain;
using Npgsql;

namespace Mowared.Integration.Tests;

/// <summary>Files, price history, renewals and alerts.</summary>
public sealed partial class PurchaseFlowTests
{
    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3];

    private static Task<HttpResponseMessage> Upload(HttpClient client, Guid rfq, byte[] content, string name = "عرض.png") =>
        client.PostAsync($"/api/rfqs/{rfq}/files?name={Uri.EscapeDataString(name)}", new ByteArrayContent(content));

    [Fact]
    public async Task A_photo_fills_the_form_and_only_a_person_can_make_it_a_quote()
    {
        Behave();
        var c = await CreateCompany();
        var id = await OpenRequest(c);
        var rfq = await RfqFor(c, id, "Supplier A");
        _app.Model.Seen = Clear(42000);
        _clock.Now = _clock.Now.AddMinutes(1);
        var looks = _app.Model.Looks;
        var result = await Ok(Upload(c.Officer, rfq, Png));
        var message = result.GetProperty("messageId").GetGuid();
        Assert.Equal(Clear(42000), result.GetProperty("text").GetString());
        Assert.Equal(42_000, result.GetProperty("reading").GetProperty("terms").GetProperty("unitPrice").GetDecimal());
        Assert.Equal(message, (await Ok(Upload(c.Officer, rfq, Png))).GetProperty("messageId").GetGuid());
        Assert.Equal(looks + 1, _app.Model.Looks); // the same file is not paid for twice

        var again = await Ok(c.Officer.PostAsync($"/api/messages/{message}/reading", null)); // after closing the form
        Assert.Equal(42_000, again.GetProperty("terms").GetProperty("unitPrice").GetDecimal());

        // Everything in it was clear, and still the agent leaves it alone.
        await Receive(c, id, "Supplier B", Clear(43000));
        Assert.Equal("NeedsPerson", await Run(c, id));
        Assert.Equal("Supplier B", Assert.Single(await List(c, id, "offers")).GetProperty("supplier").GetString());
        var waiting = (await List(c, id, "messages")).Single(m => m.GetProperty("rfqId").GetGuid() == rfq);
        Assert.Equal("NeedsPerson", waiting.GetProperty("state").GetString());
        Assert.Equal("عرض.png", waiting.GetProperty("file").GetProperty("name").GetString());

        await Ok(c.Officer.PostAsJsonAsync($"/api/rfqs/{rfq}/quotes?messageId={message}", Terms(30_000)));
        Assert.Equal("Drafted", await Run(c, id));
        var source = (await List(c, id, "offers"))[0].GetProperty("source");
        Assert.False(source.GetProperty("byAgent").GetBoolean());
        Assert.Equal(message, source.GetProperty("file").GetProperty("messageId").GetGuid());
        var picture = await c.Manager.GetAsync($"/api/messages/{message}/file");
        Assert.Equal(Png, await picture.Content.ReadAsByteArrayAsync());
        Assert.Equal("image/png", picture.Content.Headers.ContentType!.ToString());
        Assert.Equal("nosniff", picture.Headers.GetValues("X-Content-Type-Options").Single());

        var received = (await History(c, id)).First(e => Action(e) == "message.received").GetProperty("data").GetProperty("file");
        Assert.Equal(64, received.GetProperty("sha256").GetString()!.Length);
    }

    [Fact]
    public async Task A_file_that_cannot_be_read_is_kept_and_blocks_the_old_price()
    {
        Behave();
        var c = await CreateCompany();
        var id = await OpenRequest(c);
        var draft = await Draft(c, id, await Quote(c, id, "Supplier A", Terms()));
        _app.Model.Seen = null;
        _clock.Now = _clock.Now.AddMinutes(1);
        var pdf = "%PDF-1.7 <script>"u8.ToArray();
        var result = await Ok(Upload(c.Officer, await RfqFor(c, id, "Supplier A"), pdf, "../quote.pdf"));
        Assert.Equal(("", JsonValueKind.Null), (result.GetProperty("text").GetString(), result.GetProperty("reading").ValueKind));
        Assert.Equal("quote.pdf", result.GetProperty("file").GetProperty("name").GetString());

        await Fails(HttpStatusCode.Conflict, c.Officer.PostAsync($"/api/messages/{result.GetProperty("messageId").GetGuid()}/reading", null));

        // Nobody knows what the new file says, so the price before it cannot be approved.
        await Fails(HttpStatusCode.Conflict, Decide(c.Manager, draft, "Approved"));
        var source = (await List(c, id, "offers"))[0].GetProperty("source");
        Assert.Equal("quote.pdf", source.GetProperty("newerFile").GetProperty("name").GetString());
        var download = await c.Officer.GetAsync($"/api/messages/{result.GetProperty("messageId").GetGuid()}/file");
        Assert.Equal("attachment", download.Content.Headers.ContentDisposition!.DispositionType); // never opened on our address
        Assert.Contains(await History(c, id), e => Action(e) == "file.copy_failed");
    }

    [Fact]
    public async Task Files_are_private_and_checked_before_the_model_sees_them()
    {
        Behave();
        var (c, other) = (await CreateCompany(), await CreateCompany());
        var id = await OpenRequest(c);
        var rfq = await RfqFor(c, id, "Supplier A");
        _app.Model.Seen = Clear(42000);
        var looks = _app.Model.Looks;
        await Fails(HttpStatusCode.Forbidden, Upload(c.Engineer, rfq, Png));
        await Fails(HttpStatusCode.NotFound, Upload(other.Officer, rfq, Png));
        foreach (var bad in new[] { [], "<svg onload=alert(1)>"u8.ToArray(), Encoding.UTF8.GetBytes("MZ program"), [.. Png, .. new byte[MessageFile.MaxBytes]] })
            await Fails(HttpStatusCode.BadRequest, Upload(c.Officer, rfq, bad));
        Assert.Equal(looks, _app.Model.Looks);

        var message = (await Ok(Upload(c.Officer, rfq, Png))).GetProperty("messageId").GetGuid();
        await Fails(HttpStatusCode.Forbidden, c.Engineer.GetAsync($"/api/messages/{message}/file"));
        await Fails(HttpStatusCode.NotFound, other.Officer.PostAsync($"/api/messages/{message}/reading", null));
        await Fails(HttpStatusCode.NotFound, other.Manager.GetAsync($"/api/messages/{message}/file"));
        await using (var db = _fixture.Open(other.Id))
            Assert.Equal(0, await db.Database.SqlQuery<int>($"SELECT count(*)::int AS \"Value\" FROM message_files").SingleAsync());
        var withoutFile = await Receive(c, id, "Supplier B", Clear(43000));
        await using (var owner = _fixture.OpenAsOwner(c.Id))
        {
            // Even the owner login cannot change a file, or attach one contractor's file to another's message.
            Assert.Contains("cannot be changed", (await Assert.ThrowsAsync<PostgresException>(() => owner.Database.ExecuteSqlAsync($"UPDATE message_files SET name = 'x'"))).MessageText);
            Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, (await Assert.ThrowsAsync<PostgresException>(() => owner.Database.ExecuteSqlAsync(
                $"INSERT INTO message_files (id, contractor_id, message_id, name, content_type, content) SELECT {Guid.NewGuid()}, {other.Id}, {withoutFile}, 'x', content_type, content FROM message_files WHERE message_id = {message}"))).SqlState);
        }
    }

    /// <summary>Three finished comparisons at about 40,000 before VAT.</summary>
    private async Task RecentPrices(Company c, params decimal[] prices)
    {
        foreach (var price in prices) await Quote(c, await OpenRequest(c), "Supplier A", Terms(price));
    }

    [Fact]
    public async Task A_price_far_from_the_market_is_marked_and_left_to_a_person()
    {
        Behave();
        var c = await CreateCompany();
        await RecentPrices(c, 39_000, 40_000, 41_000);
        var id = await OpenRequest(c);
        await Quote(c, id, "Supplier A", Terms(30_000));
        await Quote(c, id, "Supplier B", Terms(41_000));
        var comparison = await Compare(c, id);
        Assert.Equal((40_000m, 3), (comparison.GetProperty("market").GetProperty("median").GetDecimal(), comparison.GetProperty("market").GetProperty("quotes").GetInt32()));
        var checks = comparison.GetProperty("offers").EnumerateArray().Select(o => o.GetProperty("market")).ToList();
        Assert.Equal([(-0.25m, true), (0.025m, false)], checks.Select(m => (m.GetProperty("difference").GetDecimal(), m.GetProperty("far").GetBoolean())));

        Assert.Equal("NeedsPerson", await Run(c, id));
        Assert.Empty(await List(c, id, "drafts"));
        await Fails(HttpStatusCode.Forbidden, c.Engineer.GetAsync("/api/alerts"));
        var alert = Assert.Single((await Ok(c.Officer.GetAsync("/api/alerts"))).EnumerateArray(), a => a.GetProperty("kind").GetString() == "PriceFar");
        Assert.Equal((id, "Supplier A"), (alert.GetProperty("requestId").GetGuid(), alert.GetProperty("supplier").GetString()));

        // It warns. A person who has checked may still go on.
        await Draft(c, id, comparison.GetProperty("offers")[0].GetProperty("quoteId").GetGuid());
    }

    [Fact]
    public async Task Price_history_is_for_buyers_of_one_contractor_and_the_market_forgets_old_prices()
    {
        var (c, other) = (await CreateCompany(), await CreateCompany());
        await RecentPrices(c, 39_000, 40_000, 41_000);
        var path = $"/api/materials/{c.Rebar}/prices";
        await Fails(HttpStatusCode.Forbidden, c.Engineer.GetAsync(path));
        await Fails(HttpStatusCode.NotFound, other.Officer.GetAsync(path));
        var history = await Ok(c.Officer.GetAsync(path));
        Assert.Equal([39_000m, 40_000m, 41_000m], history.GetProperty("prices").EnumerateArray().Select(p => p.GetProperty("price").GetDecimal()).Order());
        Assert.Equal(40_000m, history.GetProperty("market").GetProperty("median").GetDecimal());

        _clock.Now = _clock.Now.AddDays(MarketPrice.Days + 1);
        history = await Ok(c.Officer.GetAsync(path));
        Assert.Equal(3, history.GetProperty("prices").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, history.GetProperty("market").ValueKind);
    }

    /// <summary>Runs the worker once, the way the timer does, over every contractor in the test database.</summary>
    private Task<int> Renew() => RenewalWorker.RunOnceAsync(_app.Services.GetRequiredService<IServiceScopeFactory>(), NullLogger.Instance, CancellationToken.None);

    private static async Task<List<JsonElement>> Renewals(Company c, Guid id) =>
        [.. (await List(c, id, "rfqs")).Where(r => r.GetProperty("isRenewal").GetBoolean())];

    [Fact]
    public async Task A_supplier_is_asked_again_once_before_the_price_expires()
    {
        Behave();
        var c = await CreateCompany();
        var id = await OpenRequest(c);
        await Quote(c, id, "Supplier A", Terms(38_000, validUntil: "2027-01-12T09:00:00Z")); // two days, so due in the last twelve hours
        await Quote(c, id, "Supplier B", Terms(39_000, validUntil: "2027-01-19T09:00:00Z"));
        _clock.Now = new(2027, 1, 11, 20, 0, 0, TimeSpan.Zero);
        await Renew();
        Assert.Empty(await Renewals(c, id));

        _clock.Now = new(2027, 1, 11, 21, 0, 0, TimeSpan.Zero);
        await Task.WhenAll(Renew(), Renew()); // two servers at once
        await Renew();
        var renewal = Assert.Single(await Renewals(c, id));
        Assert.Equal(("Supplier A", 2), (renewal.GetProperty("supplier").GetString(), renewal.GetProperty("round").GetInt32()));
        var entry = Assert.Single(await History(c, id), e => Action(e) == "rfq.renewed");
        Assert.Equal("System", entry.GetProperty("actorType").GetString());

        // The old price still counts, and the agent does not take the renewal for a new round.
        Assert.Equal(2, (await List(c, id, "offers")).Count);
        Assert.Contains((await Ok(c.Officer.GetAsync("/api/alerts"))).EnumerateArray(), a => a.GetProperty("kind").GetString() == "QuoteExpiring" && a.GetProperty("requestId").GetGuid() == id);
        Assert.Equal("Drafted", await Run(c, id));

        // The answer replaces the old price, and the next full round follows on.
        await Ok(Decide(c.Manager, (await List(c, id, "drafts"))[0].GetProperty("id").GetGuid(), "AnotherRound"));
        _clock.Now = _clock.Now.AddMinutes(1);
        Assert.Equal("WaitingForSuppliers", await Run(c, id));
        Assert.Equal(2, (await List(c, id, "rfqs")).Count(r => r.GetProperty("round").GetInt32() == 3));
    }

    [Fact]
    public async Task A_renewal_during_a_draft_does_not_stop_the_agent_from_asking_another_round()
    {
        Behave();
        var c = await CreateCompany();
        var id = await OpenRequest(c);
        var draft = await Draft(c, id, await Quote(c, id, "Supplier A", Terms(validUntil: "2027-01-12T09:00:00Z")));
        _clock.Now = new(2027, 1, 12, 0, 0, 0, TimeSpan.Zero);
        await Renew();
        Assert.Single(await Renewals(c, id));
        await Receive(c, id, "Supplier A", Clear(43000));
        await Fails(HttpStatusCode.Conflict, Decide(c.Manager, draft, "Approved")); // the renewed price has not been read
        await Ok(Decide(c.Manager, draft, "AnotherRound"));
        Assert.True((await Compare(c, id)).GetProperty("agentHasWork").GetBoolean());
    }

    [Fact]
    public async Task Nobody_is_asked_again_when_the_price_does_not_matter_any_more()
    {
        Behave();
        var c = await CreateCompany();
        const string ends = "2027-01-12T09:00:00Z";
        async Task<Guid> Quoted(object terms) { var id = await OpenRequest(c); await Quote(c, id, "Supplier A", terms); return id; }
        var incomplete = await Quoted(Terms(vat: null, validUntil: ends));
        var wroteAgain = await Quoted(Terms(validUntil: ends));
        await Receive(c, wroteAgain, "Supplier A", Clear(43000));
        async Task<Guid> Decided(string kind)
        {
            var id = await Quoted(Terms(validUntil: ends));
            await Ok(Decide(c.Manager, await Draft(c, id, (await List(c, id, "offers"))[0].GetProperty("quoteId").GetGuid()), kind));
            return id;
        }
        var (rejected, ordered) = (await Decided("Rejected"), await Decided("Approved"));
        _clock.Now = new(2027, 1, 12, 0, 0, 0, TimeSpan.Zero);
        await Renew();
        foreach (var id in new[] { incomplete, wroteAgain, rejected, ordered }) Assert.Empty(await Renewals(c, id));
    }

    [Fact]
    public async Task Alerts_follow_the_data_and_stay_inside_one_contractor()
    {
        Behave();
        var (c, other) = (await CreateCompany(), await CreateCompany());
        async Task<List<string?>> Kinds(Company company, Guid id) =>
            [.. (await Ok(company.Officer.GetAsync("/api/alerts"))).EnumerateArray().Where(a => a.GetProperty("requestId").GetGuid() == id).Select(a => a.GetProperty("kind").GetString())];
        var id = await OpenRequest(c);
        var message = await Receive(c, id, "Supplier B", Clear(43000));
        Assert.Equal(["MessageWaiting"], await Kinds(c, id));
        await Ok(c.Officer.PostAsJsonAsync($"/api/rfqs/{await RfqFor(c, id, "Supplier B")}/quotes?messageId={message}", Terms(validUntil: "2027-01-20T09:00:00Z")));
        Assert.Empty(await Kinds(c, id));

        var draft = await Draft(c, id, await Quote(c, id, "Supplier A", Terms(validUntil: "2027-01-12T09:00:00Z")));
        _clock.Now = new(2027, 1, 11, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal(["DraftExpiring"], await Kinds(c, id)); // not a second line for the same quote
        Assert.Empty((await Ok(other.Officer.GetAsync("/api/alerts"))).EnumerateArray());
        _clock.Now = new(2027, 1, 12, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal(["DraftExpired"], await Kinds(c, id));
        await Ok(Decide(c.Manager, draft, "Rejected"));
        Assert.Empty(await Kinds(c, id));

        await Ok(Decide(c.Manager, await Draft(c, id, (await List(c, id, "offers"))[0].GetProperty("quoteId").GetGuid()), "Approved"));
        _clock.Now = new(2027, 1, 16, 12, 0, 0, TimeSpan.Zero);
        Assert.Equal(["DeliveryOverdue"], await Kinds(c, id));
        await Ok(c.Engineer.PostAsJsonAsync($"/api/requests/{id}/delivery", new { deliveredOn = "2027-01-16" }));
        Assert.Empty(await Kinds(c, id));
    }

    [Fact]
    public async Task The_worker_learns_which_contractors_exist_and_nothing_more()
    {
        var c = await CreateCompany();
        await using var db = _fixture.Open(null);
        Assert.Contains(c.Id, await db.Database.SqlQuery<Guid>($"SELECT contractor_id AS \"Value\" FROM list_contractor_ids()").ToListAsync());
        Assert.Empty(await db.Database.SqlQuery<string>($"SELECT name AS \"Value\" FROM contractors").ToListAsync());
    }
}

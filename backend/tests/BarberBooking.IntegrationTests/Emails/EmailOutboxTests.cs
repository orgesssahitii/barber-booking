using System.Net;
using BarberBooking.Application.Common;
using BarberBooking.Application.Common.Emails;
using BarberBooking.Domain.Enums;
using BarberBooking.Infrastructure.Persistence;
using BarberBooking.IntegrationTests.Infrastructure;
using BarberBooking.Web.Emails.Test;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BarberBooking.IntegrationTests.Emails;

/// <summary>The outbox itself: writing (rendering, idempotency, secrets) and sending (claims, retries, giving up).</summary>
public class EmailOutboxTests(DatabaseFixture fixture) : IntegrationTest(fixture)
{
    private const string Secret = "s3cret-Token_value";
    private const string MapsLink = "https://www.google.com/maps/search/?api=1&query=42.6629,21.1655";

    private DateTime Now => Clock.UtcNow.UtcDateTime;

    private sealed record TestEmailSpec(string Key = "test:1", string Language = "sq", string To = "besa@example.com")
    {
        public string? Secret { get; init; } = EmailOutboxTests.Secret;
        public DateTime? SendAfterUtc { get; init; }
        public DateTime? ExpiresUtc { get; init; }
    }

    /// <summary>Queues test emails in one unit of work, like a use case does. Returns QueueAsync's answers.</summary>
    private async Task<List<bool>> QueueAsync(params TestEmailSpec[] emails)
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var outbox = scope.ServiceProvider.GetRequiredService<IEmailOutbox>();
        var shopId = await db.Shops.Where(s => s.Slug == Seed.Slug).Select(s => s.Id).SingleAsync();

        var results = new List<bool>();
        foreach (var email in emails)
        {
            results.Add(await outbox.QueueAsync(new EmailRequest(
                shopId, EmailKind.Test, email.Key, email.Language, email.To, "Besa", new TestEmail("Besa", "2027-06-07 08:00"))
            {
                Secret = email.Secret,
                SendAfterUtc = email.SendAfterUtc,
                ExpiresUtc = email.ExpiresUtc
            }));
        }
        await db.SaveChangesAsync();
        return results;
    }

    private async Task SetAsync(Func<BarberBookingDbContext, Task> change)
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        await change(scope.ServiceProvider.GetRequiredService<BarberBookingDbContext>());
    }

    // ---------- writing ----------

    [Fact]
    public async Task Queued_email_is_rendered_in_Albanian_with_the_shop_footer_and_without_the_secret()
    {
        await QueueAsync(new TestEmailSpec());

        var email = Assert.Single(await OutboxAsync());
        Assert.Equal(EmailKind.Test, email.Kind);
        Assert.Equal("sq", email.Language);
        Assert.Equal("besa@example.com", email.ToAddress);
        Assert.Equal("Email provë nga Olluri Hair", email.Subject);
        Assert.Equal(Now, email.CreatedUtc);
        Assert.Equal(Now, email.SendAfterUtc);   // as soon as possible
        Assert.Null(email.SentUtc);

        Assert.StartsWith("<!DOCTYPE html>", email.HtmlBody);
        // The renderer writes some characters as entities (ë -> &#xEB;, + -> &#x2B;); mail apps decode them.
        var html = WebUtility.HtmlDecode(email.HtmlBody);
        Assert.Contains("<html lang=\"sq\">", html);
        Assert.Contains("Hape në Google Maps", html);
        // Logo from Email:BaseUrl on the dark header band, alt = shop name when images are blocked.
        Assert.Contains("<td bgcolor=\"#17171a\"", html);
        Assert.Contains("<img src=\"https://localhost/images/brand/logo-wordmark.png\" width=\"200\" height=\"45\" alt=\"Olluri Hair\"", html);
        Assert.DoesNotContain("logo", email.TextBody, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("href=\"tel:+38348100040\"", html);
        Assert.Contains("href=\"https://localhost/sq\"", html);   // links from Email:BaseUrl
        Assert.Contains($"href=\"{MapsLink}\"", html);

        Assert.Contains("Përshëndetje Besa,", email.TextBody);
        Assert.Contains($"Hape në Google Maps: {MapsLink}", email.TextBody);
        Assert.Contains("Adresa: Rr. Fadil Vata 57, Prishtinë", email.TextBody);

        // The token is not readable anywhere in the row: a placeholder in the bodies, encrypted on its own.
        Assert.Contains("https://localhost/sq?check=[[secret]]", email.TextBody);
        Assert.Contains("https://localhost/sq?check=[[secret]]", email.HtmlBody);
        Assert.DoesNotContain(Secret, email.HtmlBody);
        Assert.DoesNotContain(Secret, email.TextBody);
        Assert.NotNull(email.ProtectedSecret);
        Assert.DoesNotContain(Secret, email.ProtectedSecret);
    }

    [Fact]
    public async Task Queued_email_is_rendered_in_English_when_asked()
    {
        await QueueAsync(new TestEmailSpec(Language: "en"));

        var email = Assert.Single(await OutboxAsync());
        Assert.Equal("en", email.Language);
        Assert.Equal("Test email from Olluri Hair", email.Subject);
        Assert.Contains("<html lang=\"en\">", email.HtmlBody);
        Assert.Contains("Open in Google Maps", email.HtmlBody);
        Assert.Contains("href=\"https://localhost/en\"", email.HtmlBody);
        Assert.Contains("Hi Besa,", email.TextBody);
        Assert.Contains($"Open in Google Maps: {MapsLink}", email.TextBody);
    }

    [Fact]
    public async Task The_same_idempotency_key_is_queued_only_once()
    {
        Assert.Equal([true, false], await QueueAsync(new TestEmailSpec("test:same"), new TestEmailSpec("test:same")));
        Assert.Equal([false], await QueueAsync(new TestEmailSpec("test:same")));

        Assert.Single(await OutboxAsync());
    }

    [Fact]
    public async Task An_email_whose_links_need_a_secret_cannot_be_queued_without_one()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => QueueAsync(new TestEmailSpec { Secret = null }));
        Assert.Empty(await OutboxAsync());
    }

    [Fact]
    public async Task An_email_queued_but_never_saved_does_not_exist()
    {
        // The caller's change failed before SaveChanges: its email goes with it.
        await using (var scope = Fixture.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
            var shopId = await db.Shops.Select(s => s.Id).FirstAsync(TestContext.Current.CancellationToken);
            await scope.ServiceProvider.GetRequiredService<IEmailOutbox>().QueueAsync(new EmailRequest(
                shopId, EmailKind.Test, "test:lost", "sq", "besa@example.com", null, new TestEmail("Besa", "now")) { Secret = Secret },
                TestContext.Current.CancellationToken);
        }

        Assert.Empty(await OutboxAsync());
        Assert.Equal(0, await ProcessEmailsAsync());
    }

    // ---------- sending ----------

    [Fact]
    public async Task The_processor_sends_a_due_email_with_the_secret_filled_in_and_marks_it_sent()
    {
        await QueueAsync(new TestEmailSpec());

        Assert.Equal(1, await ProcessEmailsAsync());

        var sent = Assert.Single(Emails.Sent);
        Assert.Equal("besa@example.com", sent.ToAddress);
        Assert.Equal("Besa", sent.ToName);
        Assert.Equal("Olluri Hair", sent.FromName);
        Assert.Equal("Email provë nga Olluri Hair", sent.Subject);
        Assert.Contains($"https://localhost/sq?check={Secret}", sent.HtmlBody);
        Assert.Contains($"https://localhost/sq?check={Secret}", sent.TextBody);

        var row = Assert.Single(await OutboxAsync());
        Assert.Equal(Now, row.SentUtc);
        Assert.Equal(1, row.Attempts);
        Assert.Null(row.LastError);
        Assert.Null(row.ProtectedSecret);    // not needed any more
        Assert.Null(row.ClaimId);
        Assert.Null(row.ClaimedUntilUtc);
        Assert.Contains("[[secret]]", row.TextBody);   // the stored copy never gets the token

        // Nothing left to do: a second round sends nothing.
        Assert.Equal(0, await ProcessEmailsAsync());
        Assert.Single(Emails.Sent);
    }

    [Fact]
    public async Task An_email_is_not_sent_before_its_time()
    {
        await QueueAsync(new TestEmailSpec { SendAfterUtc = Now.AddHours(1) });

        Assert.Equal(0, await ProcessEmailsAsync());
        Assert.Empty(Emails.Sent);

        Clock.UtcNow = Clock.UtcNow.AddHours(1);
        Assert.Equal(1, await ProcessEmailsAsync());
        Assert.Single(Emails.Sent);
    }

    [Fact]
    public async Task A_failing_send_is_retried_after_1_5_30_and_120_minutes_then_given_up()
    {
        Emails.FailWith = _ => new IOException("Connection refused");
        await QueueAsync(new TestEmailSpec());

        int[] delays = [1, 5, 30, 120];
        for (var attempt = 1; attempt <= delays.Length; attempt++)
        {
            Assert.Equal(1, await ProcessEmailsAsync());

            var row = Assert.Single(await OutboxAsync());
            Assert.Equal(attempt, row.Attempts);
            Assert.Equal(Now.AddMinutes(delays[attempt - 1]), row.SendAfterUtc);
            Assert.Null(row.GaveUpUtc);
            Assert.Null(row.ClaimId);
            Assert.Equal("IOException: Connection refused", row.LastError);

            // Not due again until the delay has passed.
            Clock.UtcNow = Clock.UtcNow.AddMinutes(delays[attempt - 1]).AddSeconds(-1);
            Assert.Equal(0, await ProcessEmailsAsync());
            Clock.UtcNow = Clock.UtcNow.AddSeconds(1);
        }

        // Fifth failure: given up for good.
        Assert.Equal(1, await ProcessEmailsAsync());
        var final = Assert.Single(await OutboxAsync());
        Assert.Equal(5, final.Attempts);
        Assert.Equal(Now, final.GaveUpUtc);
        Assert.Null(final.SentUtc);
        Assert.Null(final.ProtectedSecret);

        Clock.UtcNow = Clock.UtcNow.AddDays(1);
        Assert.Equal(0, await ProcessEmailsAsync());
        Assert.Empty(Emails.Sent);
    }

    [Fact]
    public async Task A_send_that_fails_once_succeeds_on_the_retry()
    {
        var failures = 1;
        Emails.FailWith = _ => failures-- > 0 ? new TimeoutException("Server did not answer") : null;
        await QueueAsync(new TestEmailSpec());

        await ProcessEmailsAsync();
        Clock.UtcNow = Clock.UtcNow.AddMinutes(1);
        await ProcessEmailsAsync();

        var row = Assert.Single(await OutboxAsync());
        Assert.Equal(2, row.Attempts);
        Assert.Equal(Now, row.SentUtc);
        Assert.Null(row.LastError);
        Assert.Single(Emails.Sent);
    }

    [Fact]
    public async Task A_permanent_failure_is_given_up_at_once()
    {
        Emails.FailWith = _ => new PermanentEmailFailureException("Mailbox does not exist");
        await QueueAsync(new TestEmailSpec());

        await ProcessEmailsAsync();

        var row = Assert.Single(await OutboxAsync());
        Assert.Equal(1, row.Attempts);
        Assert.Equal(Now, row.GaveUpUtc);
        Assert.Contains("Mailbox does not exist", row.LastError);
    }

    [Fact]
    public async Task An_expired_email_is_given_up_without_sending()
    {
        await QueueAsync(new TestEmailSpec { ExpiresUtc = Now.AddMinutes(30), SendAfterUtc = Now.AddMinutes(10) });
        Clock.UtcNow = Clock.UtcNow.AddHours(1);   // e.g. the server was down until after the appointment

        Assert.Equal(1, await ProcessEmailsAsync());

        var row = Assert.Single(await OutboxAsync());
        Assert.Equal(Now, row.GaveUpUtc);
        Assert.Equal(0, row.Attempts);
        Assert.Empty(Emails.Sent);
    }

    [Fact]
    public async Task An_email_claimed_by_another_instance_is_skipped_until_its_claim_runs_out()
    {
        await QueueAsync(new TestEmailSpec());
        var claimedUntil = Now.AddMinutes(10);
        await SetAsync(db => db.EmailMessages.IgnoreQueryFilters([TenantFilter.Name])
            .ExecuteUpdateAsync(set => set.SetProperty(m => m.ClaimId, Guid.NewGuid()).SetProperty(m => m.ClaimedUntilUtc, claimedUntil)));

        Assert.Equal(0, await ProcessEmailsAsync());

        // The other instance died: once its claim has run out, this one sends the email.
        Clock.UtcNow = Clock.UtcNow.AddMinutes(11);
        Assert.Equal(1, await ProcessEmailsAsync());
        Assert.Single(Emails.Sent);
    }

    [Fact]
    public async Task Senders_running_in_parallel_send_every_email_exactly_once()
    {
        // 45 emails, batches of 20, four "app instances" at the same time.
        await QueueAsync(Enumerable.Range(1, 45).Select(i => new TestEmailSpec($"test:{i}", To: $"client{i}@example.com")).ToArray());

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(async () =>
        {
            while (await ProcessEmailsAsync() > 0) { }
        })));

        Assert.Equal(45, Emails.Sent.Count);
        Assert.Equal(45, Emails.Sent.Select(e => e.ToAddress).Distinct().Count());
        Assert.All(await OutboxAsync(), row =>
        {
            Assert.NotNull(row.SentUtc);
            Assert.Equal(1, row.Attempts);
        });
    }
}

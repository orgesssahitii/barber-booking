using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using BarberBooking.Domain.Enums;
using BarberBooking.IntegrationTests.Calendar;
using BarberBooking.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.IntegrationTests.Account;

/// <summary>"Forgot password?": the request form, the email, the one-hour single-use link.</summary>
public partial class PasswordResetTests(DatabaseFixture fixture) : StaffApiTest(fixture)
{
    private const string Email = "elira@example.test";
    private const string NewPassword = "a brand new long password";
    private const string SentNotice = "Nëse ky email i përket një llogarie të stafit, sapo ju dërguam një lidhje.";

    private DateTime Now => Clock.UtcNow.UtcDateTime;

    private async Task<string> RequestResetAsync(string email = Email, string path = "/sq/harrova-fjalekalimin")
    {
        await using var browser = StaffSession.Create(Fixture);
        var response = await browser.Client.PostAsync(path, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = await browser.GetFormTokenAsync(path),
            ["Email"] = email
        }), Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Ct));
    }

    /// <summary>Sends the queued email and returns the link the person receives.</summary>
    private async Task<string> SentLinkAsync()
    {
        await ProcessEmailsAsync();
        var email = Assert.Single(Emails.Sent, e => e.ToAddress == Email);
        var match = LinkRegex().Match(email.TextBody);
        Assert.True(match.Success, email.TextBody);
        return new Uri(match.Value).PathAndQuery;
    }

    private static async Task<HttpResponseMessage> SetPasswordAsync(StaffSession browser, string pathAndQuery, string password)
    {
        var path = pathAndQuery[..pathAndQuery.IndexOf('?', StringComparison.Ordinal)];
        var token = pathAndQuery[(pathAndQuery.IndexOf("?token=", StringComparison.Ordinal) + 7)..];
        return await browser.Client.PostAsync(path, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = await browser.GetFormTokenAsync(pathAndQuery),
            ["Token"] = token,
            ["Password"] = password,
            ["ConfirmPassword"] = password
        }), Ct);
    }

    [Fact]
    public async Task The_login_page_links_to_the_form()
    {
        await using var browser = StaffSession.Create(Fixture);
        var html = await browser.Client.GetStringAsync("/sq/hyrje", Ct);
        Assert.Contains("href=\"/sq/harrova-fjalekalimin\"", html);
    }

    [Fact]
    public async Task An_unknown_email_gets_the_same_answer_and_nothing_is_queued()
    {
        await StaffSession.CreateLoginAsync(Fixture, Seed.Elira, Email);

        var unknown = await RequestResetAsync("nobody@example.test");
        var known = await RequestResetAsync(Email);

        Assert.Contains(SentNotice, unknown);
        Assert.Contains(SentNotice, known);
        var outbox = await OutboxAsync();
        Assert.Equal([Email], outbox.Select(m => m.ToAddress));   // only the real account got an email
        Assert.Equal(1, await QueryDbAsync(db => db.StaffInvitations.CountAsync()));
    }

    [Fact]
    public async Task A_reset_link_is_emailed_works_once_and_logs_the_person_in()
    {
        await StaffSession.CreateLoginAsync(Fixture, Seed.Elira, Email);
        await RequestResetAsync();

        var queued = Assert.Single(await OutboxAsync());
        Assert.Equal(EmailKind.PasswordReset, queued.Kind);
        Assert.Equal(Seed.Elira, queued.StaffId);
        Assert.Equal("sq", queued.Language);
        Assert.Equal("Fjalëkalimi i ri për Olluri Hair", queued.Subject);
        Assert.Contains("https://localhost/sq/fjalekalim-i-ri?token=[[secret]]", queued.TextBody);
        Assert.Contains("Lidhja vlen deri më 7 qershor, ora 09:00", queued.TextBody);   // 1 hour, shop time
        Assert.Equal(Now.AddHours(1), queued.ExpiresUtc);

        var link = await SentLinkAsync();
        var invitation = await QueryDbAsync(db => db.StaffInvitations.SingleAsync());
        Assert.Equal(StaffLinkPurpose.PasswordReset, invitation.Purpose);
        Assert.Equal(Now.AddHours(1), invitation.ExpiresUtc);

        await using var browser = StaffSession.Create(Fixture);
        var page = await browser.Client.GetAsync(link, Ct);
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        Assert.Equal("no-referrer", page.Headers.GetValues("Referrer-Policy").Single());
        Assert.Contains("Zgjidhni një fjalëkalim të ri", await page.Content.ReadAsStringAsync(Ct));

        var saved = await SetPasswordAsync(browser, link, NewPassword);
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        Assert.Equal("/admin", saved.Headers.Location?.OriginalString);
        var me = await browser.Client.GetFromJsonAsync<JsonElement>("/api/staff/me", Ct);
        Assert.Equal(Seed.Elira, me.GetProperty("staffId").GetInt32());

        // The old password is gone, the new one works.
        await using var other = StaffSession.Create(Fixture);
        Assert.Equal(HttpStatusCode.OK, (await other.PostLoginAsync(Email, StaffSession.Password)).StatusCode);   // the page again, with an error
        await other.LoginAsync(Email, NewPassword);

        // Used up.
        await using var again = StaffSession.Create(Fixture);
        Assert.Equal(HttpStatusCode.NotFound, (await again.Client.GetAsync(link, Ct)).StatusCode);
    }

    [Fact]
    public async Task A_reset_signs_out_the_persons_other_sessions()
    {
        await StaffSession.CreateLoginAsync(Fixture, Seed.Elira, Email);
        await using var oldDevice = StaffSession.Create(Fixture);
        await oldDevice.LoginAsync(Email);
        await RequestResetAsync();
        var link = await SentLinkAsync();

        await using var browser = StaffSession.Create(Fixture);
        Assert.Equal(HttpStatusCode.Redirect, (await SetPasswordAsync(browser, link, NewPassword)).StatusCode);

        // The old device's cookie is checked against the security stamp within 5 minutes.
        Clock.UtcNow = Clock.UtcNow.AddMinutes(6);
        Assert.Equal(HttpStatusCode.Unauthorized, (await oldDevice.Client.GetAsync("/api/staff/me", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await browser.Client.GetAsync("/api/staff/me", Ct)).StatusCode);
    }

    [Fact]
    public async Task An_expired_link_does_not_work()
    {
        await StaffSession.CreateLoginAsync(Fixture, Seed.Elira, Email);
        await RequestResetAsync();
        var link = await SentLinkAsync();

        Clock.UtcNow = Clock.UtcNow.AddMinutes(61);

        await using var browser = StaffSession.Create(Fixture);
        var page = await browser.Client.GetAsync(link, Ct);
        Assert.Equal(HttpStatusCode.NotFound, page.StatusCode);
        Assert.Contains("href=\"/sq/harrova-fjalekalimin\"", await page.Content.ReadAsStringAsync(Ct));   // ask for a new one
    }

    [Fact]
    public async Task The_email_and_link_follow_the_pages_language()
    {
        await StaffSession.CreateLoginAsync(Fixture, Seed.Elira, Email);
        await RequestResetAsync(path: "/en/forgot-password");

        var queued = Assert.Single(await OutboxAsync());
        Assert.Equal("en", queued.Language);
        Assert.Equal("Your new password for Olluri Hair", queued.Subject);
        Assert.Contains("https://localhost/en/new-password?token=[[secret]]", queued.TextBody);
    }

    [Fact]
    public async Task A_deactivated_person_gets_nothing()
    {
        await StaffSession.CreateLoginAsync(Fixture, Seed.Elira, Email);
        await QueryDbAsync(db => db.Staff.Where(s => s.Id == Seed.Elira).ExecuteUpdateAsync(set => set.SetProperty(s => s.IsActive, false), Ct));

        Assert.Contains(SentNotice, await RequestResetAsync());
        Assert.Empty(await OutboxAsync());
    }

    [Fact]
    public async Task At_most_one_email_per_person_every_five_minutes()
    {
        await StaffSession.CreateLoginAsync(Fixture, Seed.Elira, Email);

        await RequestResetAsync();
        Clock.UtcNow = Clock.UtcNow.AddMinutes(4);
        await RequestResetAsync();
        Assert.Single(await OutboxAsync());

        Clock.UtcNow = Clock.UtcNow.AddMinutes(1);
        await RequestResetAsync();
        Assert.Equal(2, (await OutboxAsync()).Count);
    }

    [Fact]
    public async Task Setting_a_password_ends_the_persons_other_open_links()
    {
        await StaffSession.CreateLoginAsync(Fixture, Seed.Elira, Email);
        await RequestResetAsync();
        var first = await SentLinkAsync();
        Emails.Reset();
        Clock.UtcNow = Clock.UtcNow.AddMinutes(5);
        await RequestResetAsync();
        var second = await SentLinkAsync();

        await using var browser = StaffSession.Create(Fixture);
        Assert.Equal(HttpStatusCode.Redirect, (await SetPasswordAsync(browser, second, NewPassword)).StatusCode);

        await using var other = StaffSession.Create(Fixture);
        Assert.Equal(HttpStatusCode.NotFound, (await other.Client.GetAsync(first, Ct)).StatusCode);
    }

    [Fact]
    public async Task The_owners_team_list_does_not_show_a_reset_link_as_an_invitation()
    {
        // Driton has a login but never set a password (owner's link expired): asking for a reset gives him one.
        await using (var owner = await LoginAsync(Seed.Arben))
        {
            Assert.Equal(HttpStatusCode.Created, (await owner.SendJsonAsync(HttpMethod.Post,
                $"/api/staff/settings/staff/{Seed.Driton}/invitation", new { email = "driton@example.test" })).StatusCode);
        }
        Clock.UtcNow = Clock.UtcNow.AddHours(49);

        await RequestResetAsync("driton@example.test");
        Assert.Single(await OutboxAsync());

        // 49 hours later the first login has expired (12 h): log in again.
        await using var later = StaffSession.Create(Fixture);
        await later.LoginAsync($"staff{Seed.Arben}@example.test");
        var team = await JsonAsync(await later.Client.GetAsync("/api/staff/settings/staff", Ct));
        var driton = team.EnumerateArray().Single(s => s.GetProperty("id").GetInt32() == Seed.Driton);
        Assert.NotEqual("Invited", driton.GetProperty("login").GetProperty("status").GetString());
    }

    [GeneratedRegex(@"https://localhost/(sq|en)/(fjalekalim-i-ri|new-password)\?token=[A-Za-z0-9_-]+")]
    private static partial Regex LinkRegex();
}

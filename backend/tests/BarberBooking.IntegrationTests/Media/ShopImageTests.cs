using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using BarberBooking.Application.Common;
using BarberBooking.Application.Common.Emails;
using BarberBooking.Application.Media;
using BarberBooking.Domain.Entities;
using BarberBooking.Domain.Enums;
using BarberBooking.IntegrationTests.Calendar;
using BarberBooking.IntegrationTests.Infrastructure;
using BarberBooking.Tests.Shared;
using BarberBooking.Web.Emails.Test;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace BarberBooking.IntegrationTests.Media;

public class ShopImageTests(DatabaseFixture fixture) : StaffApiTest(fixture)
{
    private const string Images = "/api/staff/settings/profile/images";

    private static async Task<JsonElement> UploadAsync(StaffSession session, byte[] content, string purpose)
    {
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        var response = await session.SendFormAsync("/api/staff/settings/images",
            new MultipartFormDataContent { { file, "file", "upload.png" }, { new StringContent(purpose), "purpose" } });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await JsonAsync(response);
    }

    private static async Task<JsonElement> UseAsync(StaffSession session, string slot, int imageId)
    {
        var response = await session.SendJsonAsync(HttpMethod.Put, $"{Images}/{slot}", new { imageId });
        Assert.True(response.StatusCode == HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await JsonAsync(response);
    }

    private static int Id(JsonElement image) => image.GetProperty("id").GetInt32();

    private string[] MediaFiles() =>
        Directory.Exists(Fixture.Factory.MediaRoot) ? Directory.GetFiles(Fixture.Factory.MediaRoot, "*", SearchOption.AllDirectories) : [];

    [Fact]
    public async Task Uploaded_logo_replaces_the_default_on_the_website_dashboard_and_in_emails()
    {
        await using var session = await LoginAsync(Seed.Arben);
        var logo = await UploadAsync(session, TestImages.Png(600, 150, transparent: true), "logo");

        var branding = await UseAsync(session, "logo", Id(logo));

        var logoUrl = branding.GetProperty("logo").GetProperty("variants")[0].GetProperty("url").GetString()!;   // 480 wide
        Assert.EndsWith("/480.webp", logoUrl);
        Assert.Equal(JsonValueKind.Null, branding.GetProperty("logoMark").ValueKind);

        // Website: header and footer.
        var home = await Client.GetStringAsync("/sq", Ct);
        Assert.Equal(2, home.Split($"src=\"{logoUrl}\"").Length - 1);
        Assert.DoesNotContain("logo-wordmark.png", home);

        // Public API (booking widget).
        var shop = await Client.GetFromJsonAsync<JsonElement>($"/api/public/{Seed.Slug}", Ct);
        Assert.Equal(logoUrl, shop.GetProperty("logo").GetProperty("variants")[0].GetProperty("url").GetString());

        // Dashboard top bar: the uploaded logo, and no separate icon (the logo is shown smaller on phones).
        var admin = await session.Client.GetStringAsync("/admin", Ct);
        Assert.Contains($"data-logo-url=\"{logoUrl}\"", admin);
        Assert.Contains("data-logo-mark-url=\"\"", admin);

        // Emails: the PNG fallback (not WebP), absolute. Queued with no current shop on purpose.
        await QueueTestEmailAsync();
        var email = Assert.Single(await OutboxAsync());
        var fallback = branding.GetProperty("logo").GetProperty("fallbackUrl").GetString()!;
        Assert.EndsWith("/fallback.png", fallback);
        Assert.Contains($"src=\"https://localhost{fallback}\"", email.HtmlBody);
    }

    [Fact]
    public async Task Square_icon_is_used_in_the_dashboard_on_phones()
    {
        await using var session = await LoginAsync(Seed.Arben);
        await UseAsync(session, "logo", Id(await UploadAsync(session, TestImages.Png(600, 150), "logo")));
        var branding = await UseAsync(session, "logoMark", Id(await UploadAsync(session, TestImages.Png(300, 300), "logoMark")));

        var markUrl = branding.GetProperty("logoMark").GetProperty("url").GetString();
        var admin = await session.Client.GetStringAsync("/admin", Ct);
        Assert.Contains($"data-logo-mark-url=\"{markUrl}\"", admin);
    }

    [Fact]
    public async Task Replacing_or_removing_deletes_the_old_image_and_its_files()
    {
        await using var session = await LoginAsync(Seed.Arben);
        var first = await UploadAsync(session, TestImages.Png(600, 150), "logo");
        await UseAsync(session, "logo", Id(first));
        var firstFolder = first.GetProperty("url").GetString()!.Split('/')[^2];

        var second = await UploadAsync(session, TestImages.Png(500, 150), "logo");
        await UseAsync(session, "logo", Id(second));

        Assert.DoesNotContain(MediaFiles(), f => f.Contains(firstFolder, StringComparison.Ordinal));
        Assert.Equal([Id(second)], await QueryDbAsync(db => db.UploadedImages.Select(i => i.Id).ToListAsync(Ct)));
        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync(first.GetProperty("url").GetString(), Ct)).StatusCode);

        var removed = await session.SendJsonAsync(HttpMethod.Delete, $"{Images}/logo");
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        Assert.Equal(JsonValueKind.Null, (await JsonAsync(removed)).GetProperty("logo").ValueKind);
        Assert.Empty(MediaFiles());
        Assert.Contains("logo-wordmark.png", await Client.GetStringAsync("/sq", Ct));      // the default again

        // Audited: the shop's logo reference and the deleted image rows.
        var audit = await QueryDbAsync(db => db.AuditLogs
            .Where(a => a.EntityName == "UploadedImage" && a.Action == AuditAction.Deleted).CountAsync(Ct));
        Assert.Equal(2, audit);
    }

    [Fact]
    public async Task Hero_photo_is_responsive_and_preloaded_and_the_placeholder_stays_without_one()
    {
        // Seed: placeholder SVG as a CSS background.
        var before = await Client.GetStringAsync("/sq", Ct);
        Assert.Contains("--hero-image: url(&#x27;/images/hero.svg&#x27;)", before);
        Assert.DoesNotContain("hero-photo", before);

        await using var session = await LoginAsync(Seed.Arben);
        var hero = await UploadAsync(session, TestImages.Jpeg(2400, 1200), "hero");
        await UseAsync(session, "hero", Id(hero));

        var home = await Client.GetStringAsync("/en", Ct);
        var srcset = hero.GetProperty("srcset").GetString()!;
        Assert.Contains($"srcset=\"{srcset}\" sizes=\"100vw\"", home);
        Assert.Contains("class=\"hero-photo\"", home);
        Assert.Contains($"rel=\"preload\" as=\"image\" href=\"{hero.GetProperty("url").GetString()}\" imagesrcset=\"{srcset}\"", home);
        Assert.Contains("width=\"1600\" height=\"800\"", home);
        Assert.DoesNotContain("--hero-image", home);
    }

    [Fact]
    public async Task Slots_take_only_images_uploaded_for_them_from_the_same_shop()
    {
        await using var session = await LoginAsync(Seed.Arben);
        var gallery = await UploadAsync(session, TestImages.Jpeg(), "gallery");

        var wrong = await session.SendJsonAsync(HttpMethod.Put, $"{Images}/logo", new { imageId = Id(gallery) });
        await AssertProblemAsync(wrong, HttpStatusCode.BadRequest, "image.wrong_purpose");

        // Another shop's image is invisible here.
        var other = await TestData.AddSecondShopAsync(Fixture);
        var foreignId = await AddImageRowAsync(other.ShopId, ImagePurpose.Logo);
        var foreign = await session.SendJsonAsync(HttpMethod.Put, $"{Images}/logo", new { imageId = foreignId });
        await AssertProblemAsync(foreign, HttpStatusCode.NotFound, "image.not_found");

        Assert.Equal(HttpStatusCode.NotFound, (await session.SendJsonAsync(HttpMethod.Put, $"{Images}/favicon", new { imageId = Id(gallery) })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await session.SendJsonAsync(HttpMethod.Put, $"{Images}/1", new { imageId = Id(gallery) })).StatusCode);
    }

    [Fact]
    public async Task Owner_can_discard_an_unused_upload_but_not_one_in_use()
    {
        await using var session = await LoginAsync(Seed.Arben);
        var unused = await UploadAsync(session, TestImages.Png(600, 150), "logo");
        var used = await UploadAsync(session, TestImages.Png(600, 150), "logo");
        await UseAsync(session, "logo", Id(used));

        Assert.Equal(HttpStatusCode.NoContent, (await session.SendJsonAsync(HttpMethod.Delete, $"/api/staff/settings/images/{Id(unused)}")).StatusCode);
        await AssertProblemAsync(await session.SendJsonAsync(HttpMethod.Delete, $"/api/staff/settings/images/{Id(used)}"),
            HttpStatusCode.Conflict, "image.in_use");
        await AssertProblemAsync(await session.SendJsonAsync(HttpMethod.Delete, $"/api/staff/settings/images/{Id(unused)}"),
            HttpStatusCode.NotFound, "image.not_found");
        Assert.Equal(3, MediaFiles().Length);           // only the logo in use is left: 480.webp, 600.webp, fallback.jpg
    }

    [Fact]
    public async Task Uploads_never_used_are_deleted_after_a_day()
    {
        await using var session = await LoginAsync(Seed.Arben);
        var used = await UploadAsync(session, TestImages.Png(600, 150), "logo");
        await UseAsync(session, "logo", Id(used));
        var forgotten = await UploadAsync(session, TestImages.Jpeg(), "hero");

        Assert.Equal(0, await CleanupAsync());                                   // too young
        Fixture.Clock.UtcNow += TimeSpan.FromHours(25);
        // Yesterday's sign-in has expired (12 hours): sign in again with the same login.
        await using var nextDay = StaffSession.Create(Fixture);
        await nextDay.LoginAsync($"staff{Seed.Arben}@example.test");
        var recent = await UploadAsync(nextDay, TestImages.Jpeg(), "gallery");

        Assert.Equal(1, await CleanupAsync());
        var left = await QueryDbAsync(db => db.UploadedImages.Select(i => i.Id).OrderBy(i => i).ToListAsync(Ct));
        Assert.Equal([Id(used), Id(recent)], left);
        Assert.DoesNotContain(MediaFiles(), f => f.Contains(forgotten.GetProperty("url").GetString()!.Split('/')[^2], StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(Seed.Driton)]
    [InlineData(Seed.Vjosa)]
    public async Task Only_the_owner_may_change_the_images(int staffId)
    {
        await using var session = await LoginAsync(staffId);
        Assert.Equal(HttpStatusCode.Forbidden, (await session.Client.GetAsync(Images, Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await session.SendJsonAsync(HttpMethod.Delete, $"{Images}/logo")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await session.SendJsonAsync(HttpMethod.Delete, "/api/staff/settings/images/1")).StatusCode);
    }

    private async Task<int> CleanupAsync()
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<UnusedImageCleanup>().RunAsync(Ct);
    }

    private async Task<int> AddImageRowAsync(int shopId, ImagePurpose purpose)
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var image = new UploadedImage
        {
            ShopId = shopId, Purpose = purpose, Folder = $"shops/{shopId}/images/{Guid.NewGuid():N}",
            Width = 480, Height = 120, Widths = "480", FallbackExtension = "png", CreatedUtc = Fixture.Clock.UtcNow.UtcDateTime,
        };
        db.UploadedImages.Add(image);
        await db.SaveChangesAsync(Ct);
        return image.Id;
    }

    /// <summary>An email written the way a use case writes one; no shop is "current" in this scope.</summary>
    private async Task QueueTestEmailAsync()
    {
        await using var scope = Fixture.Factory.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<IApplicationDbContext>();
        var outbox = scope.ServiceProvider.GetRequiredService<IEmailOutbox>();
        var shopId = await db.Shops.Where(s => s.Slug == Seed.Slug).Select(s => s.Id).SingleAsync(Ct);
        await outbox.QueueAsync(new EmailRequest(shopId, EmailKind.Test, "logo-test", "sq", "besa@example.com", "Besa",
            new TestEmail("Besa", "2027-06-07 08:00")) { Secret = "not-shown" });
        await db.SaveChangesAsync(Ct);
    }
}

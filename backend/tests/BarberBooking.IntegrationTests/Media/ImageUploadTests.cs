using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using BarberBooking.Domain.Enums;
using BarberBooking.IntegrationTests.Calendar;
using BarberBooking.IntegrationTests.Infrastructure;
using BarberBooking.Tests.Shared;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.IntegrationTests.Media;

public class ImageUploadTests(DatabaseFixture fixture) : StaffApiTest(fixture)
{
    private const string Url = "/api/staff/settings/images";

    /// <summary>A form as a browser sends it; name and Content-Type are whatever the sender claims.</summary>
    private static MultipartFormDataContent Form(byte[] content, string fileName = "photo.jpg", string contentType = "image/jpeg",
        string? purpose = "hero")
    {
        var file = new ByteArrayContent(content);
        file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        var form = new MultipartFormDataContent { { file, "file", fileName } };
        if (purpose is not null)
            form.Add(new StringContent(purpose), "purpose");
        return form;
    }

    private string MediaRoot => Fixture.Factory.MediaRoot;

    [Fact]
    public async Task Owner_uploads_a_phone_photo_and_gets_clean_resized_copies()
    {
        await using var session = await LoginAsync(Seed.Arben);

        var response = await session.SendFormAsync(Url, Form(TestImages.JpegWithExif(2000, 1000, orientation: 6), "anna-before.jpg"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var image = await JsonAsync(response);
        Assert.Equal("Hero", image.GetProperty("purpose").GetString());
        // Upright: portrait 1000 × 2000 -> 480 and 960 wide, plus its own 1000 (never upscaled to 1600).
        Assert.Equal([480, 960, 1000], image.GetProperty("variants").EnumerateArray().Select(v => v.GetProperty("width").GetInt32()));
        Assert.Equal(1000, image.GetProperty("width").GetInt32());
        Assert.Equal(2000, image.GetProperty("height").GetInt32());
        var url = image.GetProperty("url").GetString()!;
        Assert.Matches("^/media/shops/[0-9]+/images/[0-9a-f]{32}/1000\\.webp$", url);
        Assert.DoesNotContain("anna", url);                                         // the upload's name is never used
        Assert.Equal(response.Headers.Location?.ToString(), url);
        Assert.Contains("/480.webp 480w, ", image.GetProperty("srcset").GetString());
        Assert.EndsWith("/fallback.jpg", image.GetProperty("fallbackUrl").GetString());

        // Served with a fixed type, cached for a year, no sniffing, nothing may run.
        var served = await Client.GetAsync(url, Ct);
        Assert.Equal(HttpStatusCode.OK, served.StatusCode);
        Assert.Equal("image/webp", served.Content.Headers.ContentType?.MediaType);
        Assert.Equal("public, max-age=31536000, immutable", served.Headers.CacheControl?.ToString());
        Assert.Equal("nosniff", served.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Contains("sandbox", served.Headers.GetValues("Content-Security-Policy").Single());
        var bytes = await served.Content.ReadAsByteArrayAsync(Ct);
        Assert.False(TestImages.Contains(bytes, TestImages.SecretNote));
        Assert.False(TestImages.Contains(bytes, "Exif"));

        // On disk: only our files, none carrying the EXIF text or GPS block.
        var files = Directory.GetFiles(MediaRoot, "*", SearchOption.AllDirectories);
        Assert.Equal(["1000.webp", "480.webp", "960.webp", "fallback.jpg"], files.Select(Path.GetFileName).Order());
        Assert.All(files, f => Assert.False(TestImages.Contains(File.ReadAllBytes(f), TestImages.SecretNote)));

        // Row: who and when; audited.
        var row = await QueryDbAsync(db => db.UploadedImages.SingleAsync(Ct));
        Assert.Equal(ImagePurpose.Hero, row.Purpose);
        Assert.NotNull(row.CreatedBy);
        var audit = await QueryDbAsync(db => db.AuditLogs.SingleAsync(a => a.EntityName == "UploadedImage", Ct));
        Assert.Equal(row.CreatedBy, audit.UserId);
    }

    [Fact]
    public async Task Transparent_png_logo_keeps_a_png_fallback()
    {
        await using var session = await LoginAsync(Seed.Arben);

        var response = await session.SendFormAsync(Url, Form(TestImages.Png(500, 120, transparent: true), "logo.png", "image/png", "logo"));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var image = await JsonAsync(response);
        Assert.True(image.GetProperty("hasTransparency").GetBoolean());
        var fallback = await Client.GetAsync(image.GetProperty("fallbackUrl").GetString(), Ct);
        Assert.Equal("image/png", fallback.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("hello, this is not a photo", "notes.jpg", "image/jpeg")]                           // renamed text
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\"><script>alert(1)</script></svg>", "logo.svg", "image/svg+xml")]
    [InlineData("<svg xmlns=\"http://www.w3.org/2000/svg\" onload=\"alert(1)\"/>", "logo.png", "image/png")]
    [InlineData("GIF89a\u0001\u0000\u0001\u0000", "animation.gif", "image/gif")]
    public async Task Other_files_are_refused_by_content(string content, string fileName, string contentType)
    {
        await using var session = await LoginAsync(Seed.Arben);

        var response = await session.SendFormAsync(Url, Form(Encoding.UTF8.GetBytes(content), fileName, contentType));

        var problem = await AssertProblemAsync(response, HttpStatusCode.BadRequest, "image.unsupported_type");
        Assert.True(problem.GetProperty("errors").TryGetProperty("file", out _));
        Assert.Equal(0, await QueryDbAsync(db => db.UploadedImages.CountAsync(Ct)));
        Assert.Empty(Directory.Exists(MediaRoot) ? Directory.GetFiles(MediaRoot, "*", SearchOption.AllDirectories) : []);
    }

    [Fact]
    public async Task A_broken_jpeg_is_unreadable()
    {
        await using var session = await LoginAsync(Seed.Arben);
        byte[] broken = [.. TestImages.Jpeg()[..20], .. new byte[200]];

        var response = await session.SendFormAsync(Url, Form(broken));

        await AssertProblemAsync(response, HttpStatusCode.BadRequest, "image.unreadable");
    }

    [Theory]
    [InlineData(10 * 1024 * 1024 + 1)]          // just over the limit
    [InlineData(11 * 1024 * 1024)]              // over the whole request limit: the form reader stops early
    public async Task Files_over_10_MB_are_refused(int size)
    {
        await using var session = await LoginAsync(Seed.Arben);
        var content = new byte[size];
        TestImages.Jpeg().CopyTo(content, 0);

        var response = await session.SendFormAsync(Url, Form(content));

        await AssertProblemAsync(response, HttpStatusCode.RequestEntityTooLarge, "image.too_large");
    }

    [Fact]
    public async Task File_and_purpose_are_required()
    {
        await using var session = await LoginAsync(Seed.Arben);

        await AssertProblemAsync(await session.SendFormAsync(Url, new MultipartFormDataContent { { new StringContent("hero"), "purpose" } }),
            HttpStatusCode.BadRequest, "image.missing");
        await AssertProblemAsync(await session.SendFormAsync(Url, Form(TestImages.Jpeg(), purpose: null)),
            HttpStatusCode.BadRequest, "image.invalid_purpose");
        await AssertProblemAsync(await session.SendFormAsync(Url, Form(TestImages.Jpeg(), purpose: "3")),
            HttpStatusCode.BadRequest, "image.invalid_purpose");
        // Gallery photos only through /settings/gallery (it needs the people-in-the-photo permission).
        await AssertProblemAsync(await session.SendFormAsync(Url, Form(TestImages.Jpeg(), purpose: "gallery")),
            HttpStatusCode.BadRequest, "image.invalid_purpose");
    }

    [Theory]
    [InlineData(Seed.Driton)]       // Staff
    [InlineData(Seed.Vjosa)]        // Reception
    public async Task Only_the_owner_may_upload(int staffId)
    {
        await using var session = await LoginAsync(staffId);
        var response = await session.SendFormAsync(Url, Form(TestImages.Jpeg()));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Anonymous_and_cross_site_uploads_are_refused()
    {
        var anonymous = await Client.PostAsync(Url, Form(TestImages.Jpeg()), Ct);
        await AssertProblemAsync(anonymous, HttpStatusCode.Unauthorized, "auth.unauthenticated");

        // Logged in, but without the antiforgery header (what a form on another site would send).
        await using var session = await LoginAsync(Seed.Arben);
        var forged = await session.Client.PostAsync(Url, Form(TestImages.Jpeg()), Ct);
        await AssertProblemAsync(forged, HttpStatusCode.BadRequest, "antiforgery.invalid");
    }

    [Fact]
    public async Task Uploads_are_rate_limited()
    {
        await using var factory = Fixture.Factory.WithWebHostBuilder(builder =>
            builder.UseSetting("RateLimiting:Uploads:PermitLimit", "2"));
        using var client = factory.CreateClient();

        var statuses = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++)
            statuses.Add((await client.PostAsync(Url, Form(TestImages.Jpeg()), Ct)).StatusCode);

        // The limiter counts before authorization: a flood is stopped before any work.
        Assert.Equal([HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, HttpStatusCode.TooManyRequests], statuses);
    }

    [Fact]
    public async Task Only_image_types_are_served_from_the_media_folder()
    {
        var folder = Path.Combine(MediaRoot, "shops", "1", "images", "test");
        Directory.CreateDirectory(folder);
        await File.WriteAllTextAsync(Path.Combine(folder, "evil.svg"), "<svg onload=\"alert(1)\"/>", Ct);
        await File.WriteAllTextAsync(Path.Combine(folder, "evil.html"), "<script>alert(1)</script>", Ct);
        await File.WriteAllBytesAsync(Path.Combine(folder, "480.webp.part"), TestImages.WebP(), Ct);

        foreach (var name in new[] { "evil.svg", "evil.html", "480.webp.part" })
            Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync($"/media/shops/1/images/test/{name}", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync("/media/../appsettings.json", Ct)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Client.GetAsync("/media/%2e%2e/appsettings.json", Ct)).StatusCode);
    }
}

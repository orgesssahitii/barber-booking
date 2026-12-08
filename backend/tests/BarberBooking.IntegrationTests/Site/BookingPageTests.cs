using System.Net;
using BarberBooking.IntegrationTests.Infrastructure;

namespace BarberBooking.IntegrationTests.Site;

/// <summary>The booking pages host the React widget: mount point, data attributes and script tags.</summary>
public class BookingPageTests(DatabaseFixture fixture) : IntegrationTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("/sq/rezervo", "sq", "/sq/rezervimi/{token}")]
    [InlineData("/en/book", "en", "/en/booking/{token}")]
    public async Task Booking_page_renders_the_widget_mount_point_with_shop_language_and_api_base(
        string path, string language, string manageUrl)
    {
        var html = await Client.GetStringAsync(path, Ct);

        Assert.Contains("id=\"booking-root\"", html);
        Assert.Contains("data-shop-slug=\"olluri-hair\"", html);
        Assert.Contains($"data-language=\"{language}\"", html);
        Assert.Contains("data-api-base=\"/api/public\"", html);
        Assert.Contains($"data-manage-url=\"{manageUrl}\"", html);
        Assert.Contains("data-mode=\"book\"", html);
    }

    [Theory]
    [InlineData("/sq/rezervimi/Ab-c_123", "sq", "/sq/rezervo", "/en/booking/Ab-c_123")]
    [InlineData("/en/booking/Ab-c_123", "en", "/en/book", "/sq/rezervimi/Ab-c_123")]
    public async Task Manage_page_mounts_the_widget_in_manage_mode_with_the_token(
        string path, string language, string bookingUrl, string otherLanguageUrl)
    {
        var response = await Client.GetAsync(path, Ct);
        var html = await response.Content.ReadAsStringAsync(Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("data-mode=\"manage\"", html);
        Assert.Contains("data-token=\"Ab-c_123\"", html);
        Assert.Contains($"data-language=\"{language}\"", html);
        Assert.Contains($"data-booking-url=\"{bookingUrl}\"", html);
        // The language switch keeps the customer on their booking.
        Assert.Contains($"class=\"language-switch\" href=\"{otherLanguageUrl}\"", html);
    }

    [Fact]
    public async Task Manage_page_is_private_not_indexed_cached_or_leaked_as_referer()
    {
        var response = await Client.GetAsync("/sq/rezervimi/Ab-c_123", Ct);
        var html = await response.Content.ReadAsStringAsync(Ct);

        Assert.Contains("<meta name=\"robots\" content=\"noindex\" />", html);
        Assert.DoesNotContain("rel=\"canonical\"", html);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("no-referrer", Assert.Single(response.Headers.GetValues("Referrer-Policy")));
    }

    [Theory]
    [InlineData("/sq/rezervimi/not%20a%20token")]
    [InlineData("/en/booking/abc.def")]
    public async Task Manage_page_with_an_impossible_token_is_404(string path)
    {
        var response = await Client.GetAsync(path, Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task With_the_dev_server_switched_on_the_page_loads_the_widget_from_vite()
    {
        await using var factory = Fixture.Factory.WithWebHostBuilder(builder =>
            builder.UseSetting("Vite:UseDevServer", "true"));
        using var client = factory.CreateClient();

        var html = await client.GetStringAsync("/sq/rezervo", Ct);

        Assert.Contains("<script type=\"module\" src=\"http://localhost:5173/@vite/client\"></script>", html);
        Assert.Contains("http://localhost:5173/@react-refresh", html);
        Assert.Contains("<script type=\"module\" src=\"http://localhost:5173/src/entries/booking.tsx\"></script>", html);
    }

    [Fact]
    public async Task Without_the_dev_server_the_page_loads_the_built_files_or_says_the_build_is_missing()
    {
        var response = await Client.GetAsync("/sq/rezervo", Ct);
        var html = await response.Content.ReadAsStringAsync(Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.DoesNotContain("localhost:5173", html);
        // Depends on whether `npm run build` has run on this machine; either way the page must work.
        Assert.True(
            html.Contains("<script type=\"module\" src=\"/app/assets/booking-") ||
            html.Contains("<!-- Frontend entry 'booking' not built"),
            "Expected the built booking script or the 'not built' comment.");
    }
}

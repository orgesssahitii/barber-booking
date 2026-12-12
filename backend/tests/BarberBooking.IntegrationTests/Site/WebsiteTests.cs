using System.Net;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using BarberBooking.IntegrationTests.Infrastructure;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.IntegrationTests.Site;

/// <summary>The public pages render the seeded shop from the database, with SEO tags, sitemap and robots.txt.</summary>
public partial class WebsiteTests(DatabaseFixture fixture) : IntegrationTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static readonly TheoryData<string> AllPages =
        ["/sq", "/sq/sherbimet", "/sq/galeria", "/sq/kontakti", "/sq/rezervo",
         "/en", "/en/services", "/en/gallery", "/en/contact", "/en/book"];

    private async Task<string> GetHtmlAsync(string path)
    {
        var response = await Client.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        // Decoded, so assertions read like the page text (the encoder writes "+" as &#x2B;).
        return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync(Ct));
    }

    private static string Title(string html) => TitleRegex().Match(html).Groups[1].Value;

    [GeneratedRegex("<title>(.*?)</title>")]
    private static partial Regex TitleRegex();

    [Fact]
    public async Task Home_shows_hero_departments_hours_and_gallery()
    {
        var html = await GetHtmlAsync("/sq");

        Assert.Contains("<h1>Olluri Hair</h1>", html);
        Assert.Contains("href=\"/sq/rezervo\">Rezervo tani</a>", html);
        Assert.Contains("--hero-image", html);
        Assert.Contains("href=\"/sq/sherbimet#dept-", html);       // department cards
        Assert.Contains("5 shërbime · nga 4 €", html);              // men: 5 services, cheapest 4 €
        Assert.Contains("Sot: 09:00 – 20:00", html);                // test clock: Monday
        Assert.Contains("class=\"today\"", html);
        Assert.Equal(6, Regex.Count(html, "<figure class=\"gallery-item\">"));   // gallery strip
        Assert.Contains("\"@type\":\"HairSalon\"", html);            // structured data
    }

    [Fact]
    public async Task Services_lists_every_service_with_price_and_duration_per_language()
    {
        var sq = await GetHtmlAsync("/sq/sherbimet");
        Assert.Contains("Qethje + mjekër", sq);
        Assert.Contains("<span class=\"service-price\">35 €</span>", sq);   // Colouring
        Assert.Contains("1 orë 30 min", sq);

        var en = await GetHtmlAsync("/en/services");
        Assert.Contains("Haircut + beard", en);
        Assert.Contains("<span class=\"service-price\">€35</span>", en);
        Assert.Contains("1 h 30 min", en);
        Assert.Contains("id=\"dept-", en);
    }

    [Fact]
    public async Task Gallery_shows_only_published_images()
    {
        await QueryDbAsync(db => db.GalleryImages
            .Where(g => g.Url == "/images/gallery/placeholder-1.svg")
            .ExecuteUpdateAsync(s => s.SetProperty(g => g.IsPublished, false), Ct));

        var html = await GetHtmlAsync("/en/gallery");

        Assert.DoesNotContain("placeholder-1.svg", html);
        Assert.Contains("placeholder-2.svg", html);
        Assert.Contains("<figcaption aria-hidden=\"true\">Colouring</figcaption>", html);   // English caption (= the alt text)
    }

    [Fact]
    public async Task Contact_has_click_to_call_hours_and_map()
    {
        var html = await GetHtmlAsync("/sq/kontakti");

        Assert.Contains("href=\"tel:+38348100040\"", html);
        Assert.Contains("https://maps.google.com/maps?q=42.6629,21.1655", html);
        Assert.Contains("Mbyllur", html);                                  // Sunday
    }

    [Theory]
    [MemberData(nameof(AllPages))]
    public async Task Every_page_has_seo_tags(string path)
    {
        var html = await GetHtmlAsync(path);

        Assert.Matches("<meta name=\"description\" content=\".{20,}\"", html);
        Assert.Contains($"<link rel=\"canonical\" href=\"http://localhost{path}\" />", html);
        Assert.Contains("hreflang=\"sq\" href=\"http://localhost/sq", html);
        Assert.Contains("hreflang=\"en\" href=\"http://localhost/en", html);
        Assert.Contains("hreflang=\"x-default\" href=\"http://localhost/sq", html);
        Assert.Contains("<meta property=\"og:image\" content=\"http://localhost/images/og-image.png\" />", html);
        Assert.DoesNotContain("noindex", html);
    }

    [Theory]
    [MemberData(nameof(AllPages))]
    public async Task Every_page_shows_the_logo_and_the_brand_icons(string path)
    {
        var html = await GetHtmlAsync(path);

        // Header and footer: the wordmark with its size (no layout shift), named for screen readers.
        Assert.Equal(2, CountOf(html, "<img src=\"/images/brand/logo-wordmark.png\" width=\"507\" height=\"114\" alt=\"Olluri Hair\""));
        Assert.Contains("<link rel=\"icon\" href=\"/favicon.ico\"", html);
        Assert.Contains("<link rel=\"icon\" href=\"/images/brand/favicon-32x32.png\" type=\"image/png\" sizes=\"32x32\" />", html);
        Assert.Contains("<link rel=\"apple-touch-icon\" href=\"/images/brand/apple-touch-icon.png\" />", html);
    }

    [Theory]
    [InlineData("/favicon.ico")]
    [InlineData("/images/brand/logo-wordmark.png")]
    [InlineData("/images/brand/apple-touch-icon.png")]
    [InlineData("/images/brand/icon-192.png")]
    [InlineData("/images/brand/icon-512.png")]
    [InlineData("/images/og-image.png")]
    public async Task Brand_files_are_served(string path)
    {
        var response = await Client.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    private static int CountOf(string text, string part)
    {
        var count = 0;
        for (var i = text.IndexOf(part, StringComparison.Ordinal); i >= 0; i = text.IndexOf(part, i + part.Length, StringComparison.Ordinal))
            count++;
        return count;
    }

    [Fact]
    public async Task Titles_are_unique_per_page_and_language()
    {
        var titles = new List<string>();
        foreach (var path in AllPages)
            titles.Add(Title(await GetHtmlAsync(path)));

        Assert.All(titles, t => Assert.Contains("Olluri Hair", t));
        Assert.Equal(titles.Count, titles.Distinct().Count());
    }

    [Fact]
    public async Task Missing_page_shows_the_site_404_page_without_indexing()
    {
        var response = await Client.GetAsync("/en/nothing-here", Ct);
        var html = await response.Content.ReadAsStringAsync(Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("<meta name=\"robots\" content=\"noindex\" />", html);
        Assert.Contains("Page not found", html);
    }

    [Fact]
    public async Task Sitemap_lists_every_page_in_both_languages_with_alternates()
    {
        var response = await Client.GetAsync("/sitemap.xml", Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/xml", response.Content.Headers.ContentType?.MediaType);

        var xml = XDocument.Parse(await response.Content.ReadAsStringAsync(Ct));
        XNamespace ns = "http://www.sitemaps.org/schemas/sitemap/0.9";
        XNamespace xhtml = "http://www.w3.org/1999/xhtml";

        var locs = xml.Descendants(ns + "loc").Select(l => l.Value).ToList();
        Assert.Equal(AllPages.Select(p => "http://localhost" + p).Order(), locs.Order());
        Assert.All(xml.Descendants(ns + "url"), url => Assert.Equal(3, url.Elements(xhtml + "link").Count()));
    }

    [Fact]
    public async Task Robots_blocks_api_and_points_to_the_sitemap()
    {
        var text = await Client.GetStringAsync("/robots.txt", Ct);

        Assert.Contains("Disallow: /api/", text);
        Assert.Contains("Sitemap: http://localhost/sitemap.xml", text);
    }
}

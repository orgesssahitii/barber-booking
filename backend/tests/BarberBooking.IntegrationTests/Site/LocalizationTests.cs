using System.Net;
using BarberBooking.IntegrationTests.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;

namespace BarberBooking.IntegrationTests.Site;

public class LocalizationTests(DatabaseFixture fixture) : IntegrationTest(fixture)
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly HttpClient _noRedirects =
        fixture.Factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private async Task<string> GetHtmlAsync(string path)
    {
        var response = await Client.GetAsync(path, Ct);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.Content.ReadAsStringAsync(Ct);
    }

    [Fact]
    public async Task Root_redirects_to_albanian_home()
    {
        var response = await _noRedirects.GetAsync("/", Ct);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/sq", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Root_redirect_answers_head_requests()
    {
        using var request = new HttpRequestMessage(HttpMethod.Head, "/");
        var response = await _noRedirects.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/sq", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Old_albanian_address_redirect_answers_head_requests()
    {
        using var request = new HttpRequestMessage(HttpMethod.Head, "/rezervo");
        var response = await _noRedirects.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.MovedPermanently, response.StatusCode);
        Assert.Equal("/sq/rezervo", response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Website_page_answers_head_requests()
    {
        using var request = new HttpRequestMessage(HttpMethod.Head, "/sq/sherbimet");
        var response = await Client.SendAsync(request, Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
    }

    [Theory]
    [InlineData("/sherbimet", "/sq/sherbimet")]
    [InlineData("/galeria", "/sq/galeria")]
    [InlineData("/kontakti", "/sq/kontakti")]
    [InlineData("/rezervo", "/sq/rezervo")]
    public async Task Old_albanian_addresses_redirect_permanently(string from, string to)
    {
        var response = await _noRedirects.GetAsync(from, Ct);

        Assert.Equal(HttpStatusCode.MovedPermanently, response.StatusCode);
        Assert.Equal(to, response.Headers.Location?.OriginalString);
    }

    [Theory]
    [InlineData("/sq", "sq")]
    [InlineData("/sq/sherbimet", "sq")]
    [InlineData("/sq/galeria", "sq")]
    [InlineData("/sq/kontakti", "sq")]
    [InlineData("/sq/rezervo", "sq")]
    [InlineData("/en", "en")]
    [InlineData("/en/services", "en")]
    [InlineData("/en/gallery", "en")]
    [InlineData("/en/contact", "en")]
    [InlineData("/en/book", "en")]
    public async Task Every_page_exists_in_both_languages(string path, string language)
    {
        var html = await GetHtmlAsync(path);

        Assert.Contains($"<html lang=\"{language}\">", html);
    }

    [Fact]
    public async Task Albanian_page_uses_albanian_texts_and_links_to_the_english_page()
    {
        var html = await GetHtmlAsync("/sq/sherbimet");

        Assert.Contains("<h1>Shërbimet dhe çmimet</h1>", html);   // real characters, not &#xEB;
        Assert.Contains("href=\"/sq/galeria\"", html);             // navigation stays in Albanian
        Assert.Contains("href=\"/en/services\" hreflang=\"en\"", html);   // switcher: same page, other language
    }

    [Fact]
    public async Task English_page_uses_english_texts_and_links_to_the_albanian_page()
    {
        var html = await GetHtmlAsync("/en/services");

        Assert.Contains("<h1>Services and prices</h1>", html);
        Assert.Contains("href=\"/en/gallery\"", html);
        Assert.Contains("href=\"/sq/sherbimet\" hreflang=\"sq\"", html);
    }

    [Fact]
    public async Task Switcher_keeps_the_query_string()
    {
        var html = await GetHtmlAsync("/sq/galeria?page=2");

        Assert.Contains("href=\"/en/gallery?page=2\"", html);
    }

    [Theory]
    [InlineData("/fr/services")]
    [InlineData("/sq/services")]      // English slug under the Albanian prefix
    [InlineData("/Home/Privacy")]     // template leftovers are gone
    public async Task Unknown_addresses_return_404(string path)
    {
        var response = await Client.GetAsync(path, Ct);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Api_is_not_affected_by_the_language_prefix()
    {
        var response = await Client.GetAsync("/api/public/olluri-hair", Ct);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }
}

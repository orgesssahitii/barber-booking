using BarberBooking.Application.Settings.Profile;

namespace BarberBooking.UnitTests.Settings;

// The same cases are in frontend/src/admin/settings/profileRules.test.ts.
public class SocialLinksTests
{
    [Theory]
    [InlineData("https://www.instagram.com/ollurihair/", "https://www.instagram.com/ollurihair/")]
    [InlineData(" https://instagram.com/ollurihair ", "https://instagram.com/ollurihair")]
    [InlineData("https://WWW.Instagram.com/ollurihair", "https://www.instagram.com/ollurihair")]
    public void Accepts_https_links_to_the_network(string text, string stored) =>
        Assert.Equal(stored, SocialLinks.Normalize(text, SocialLinks.InstagramHosts));

    [Theory]
    [InlineData("http://www.instagram.com/ollurihair")]              // not https
    [InlineData("javascript:alert(1)")]
    [InlineData("www.instagram.com/ollurihair")]                      // no scheme
    [InlineData("https://www.instagram.com/")]                        // no page
    [InlineData("https://instagram.com@evil.example/ollurihair")]     // user info: the host is evil.example
    [InlineData("https://www.instagram.com.evil.example/ollurihair")]
    [InlineData("https://www.instagram.com:8443/ollurihair")]
    [InlineData("https://www.facebook.com/ollurihair")]               // another network
    public void Refuses_everything_else(string text) =>
        Assert.Null(SocialLinks.Normalize(text, SocialLinks.InstagramHosts));

    [Fact]
    public void Each_network_has_its_own_hosts()
    {
        Assert.NotNull(SocialLinks.Normalize("https://m.facebook.com/ollurihair", SocialLinks.FacebookHosts));
        Assert.NotNull(SocialLinks.Normalize("https://www.tiktok.com/@ollurihair", SocialLinks.TikTokHosts));
        Assert.Null(SocialLinks.Normalize("https://www.tiktok.com/@ollurihair", SocialLinks.FacebookHosts));
    }
}

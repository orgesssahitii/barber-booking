using BarberBooking.Application.Settings.Profile;

namespace BarberBooking.UnitTests.Settings;

// The same cases are in frontend/src/admin/settings/mapLocation.test.ts: keep both lists in step.
public class MapLocationTests
{
    [Theory]
    [InlineData("42.6629, 21.1655", 42.6629, 21.1655)]
    [InlineData("  42.6629,21.1655 ", 42.6629, 21.1655)]
    [InlineData("42.6629 21.1655", 42.6629, 21.1655)]
    [InlineData("42.6629; 21.1655", 42.6629, 21.1655)]
    [InlineData("-33.8568, 151.2153", -33.8568, 151.2153)]
    [InlineData("42.66293456789, 21.16551234567", 42.662935, 21.165512)]
    // Place link: the pin (!3d/!4d) wins over the map centre (@).
    [InlineData("https://www.google.com/maps/place/Olluri+Hair/@42.6600,21.1600,17z/data=!3m1!4b1!4m6!3m5!1s0x0:0x0!8m2!3d42.6629!4d21.1655!16s", 42.6629, 21.1655)]
    [InlineData("https://www.google.com/maps/@42.6629,21.1655,17z", 42.6629, 21.1655)]
    [InlineData("https://www.google.com/maps?q=42.6629,21.1655", 42.6629, 21.1655)]
    [InlineData("https://maps.google.com/?q=42.6629%2C21.1655", 42.6629, 21.1655)]
    [InlineData("https://www.google.com/maps/search/?api=1&query=42.6629,21.1655", 42.6629, 21.1655)]
    [InlineData("https://www.google.com/maps/dir/?api=1&destination=42.6629,21.1655", 42.6629, 21.1655)]
    [InlineData("https://www.google.com/maps?ll=42.6629,21.1655&z=16", 42.6629, 21.1655)]
    [InlineData("https://www.google.com/maps/search/42.6629,+21.1655", 42.6629, 21.1655)]
    [InlineData("https://www.google.com/maps/place/42.6629,21.1655/", 42.6629, 21.1655)]
    [InlineData("https://www.google.al/maps/@42.6629,21.1655,15z", 42.6629, 21.1655)]
    [InlineData("https://www.google.co.uk/maps?q=42.6629,21.1655", 42.6629, 21.1655)]
    public void Reads_coordinates(string text, double latitude, double longitude)
    {
        var result = MapLocation.Parse(text);

        Assert.Equal(MapLocationStatus.Found, result.Status);
        Assert.Equal(latitude, result.Latitude);
        Assert.Equal(longitude, result.Longitude);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Nothing_entered_means_no_map(string? text) =>
        Assert.Equal(MapLocationStatus.Empty, MapLocation.Parse(text).Status);

    [Theory]
    [InlineData("https://maps.app.goo.gl/AbCdEf123")]
    [InlineData("https://goo.gl/maps/AbCdEf123")]
    public void Short_links_are_explained_not_followed(string text) =>
        Assert.Equal(MapLocationStatus.ShortLink, MapLocation.Parse(text).Status);

    [Theory]
    [InlineData("https://www.openstreetmap.org/#map=17/42.6629/21.1655")]
    [InlineData("https://evil.example/maps/@42.6629,21.1655,17z")]
    [InlineData("https://google.com.evil.example/maps/@42.6629,21.1655,17z")]
    public void Other_sites_are_refused(string text) =>
        Assert.Equal(MapLocationStatus.NotGoogleMaps, MapLocation.Parse(text).Status);

    [Theory]
    [InlineData("Rr. Fadil Vata 57, Prishtinë")]
    [InlineData("91, 21")]                      // latitude out of range
    [InlineData("42.66, 181")]                  // longitude out of range
    [InlineData("https://www.google.com/maps/place/Olluri+Hair")]
    [InlineData("https://www.google.com/maps?q=Olluri+Hair")]
    [InlineData("javascript:alert(1)")]
    public void Text_without_coordinates_is_refused(string text) =>
        Assert.Equal(MapLocationStatus.NoCoordinates, MapLocation.Parse(text).Status);

    [Fact]
    public void Formats_with_six_decimals_and_a_dot() =>
        Assert.Equal("42.6629, -21.165512", MapLocation.Format(42.6629, -21.1655123));
}

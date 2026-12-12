using System.Globalization;
using System.Text.RegularExpressions;

namespace BarberBooking.Application.Settings.Profile;

public enum MapLocationStatus
{
    /// <summary>Nothing entered: the shop has no map pin (the contact page shows the address only).</summary>
    Empty,
    Found,
    /// <summary>A maps.app.goo.gl / goo.gl link: the coordinates are not in the text (see <see cref="MapLocation"/>).</summary>
    ShortLink,
    /// <summary>A link that is not from Google Maps.</summary>
    NotGoogleMaps,
    /// <summary>No coordinates found, or they are outside -90..90 / -180..180.</summary>
    NoCoordinates,
}

public readonly record struct MapLocationResult(MapLocationStatus Status, double? Latitude = null, double? Longitude = null);

/// <summary>
/// Reads a map pin from what the owner pasted. Pure text work: the link is never opened.
/// Accepted:
///   - coordinates "42.6629, 21.1655" (also separated by a space or ";"), as Google Maps copies them on right-click;
///   - Google Maps links (google.com / google.&lt;country&gt;, www. or maps.) carrying the coordinates:
///     a place link ".../place/...!3d42.66!4d21.16..." (the pin itself, preferred over the map centre),
///     "?q=", "?query=", "?ll=", "?destination=", "?daddr=", "?center=" with "lat,lng",
///     ".../search/42.66,+21.16", ".../place/42.66,21.16", and the map centre "@42.66,21.16,17z".
/// Not accepted: short share links (maps.app.goo.gl, goo.gl/maps). Their target is only known by following the
/// redirect, and the server never fetches URLs that users type in (no requests to arbitrary addresses on their
/// behalf, SSRF). The owner opens the short link in the browser and pastes the long address from the address bar,
/// or right-clicks the pin and copies the coordinates.
/// The same rules (and test cases) are ported to the dashboard (settings/mapLocation.ts) for a live preview.
/// </summary>
public static partial class MapLocation
{
    private const string Number = @"-?\d{1,3}(?:\.\d+)?";

    [GeneratedRegex(@"^\s*(" + Number + @")\s*[,;\s]\s*(" + Number + @")\s*$")]
    private static partial Regex PlainPair();

    [GeneratedRegex(@"!3d(" + Number + @")!4d(" + Number + ")")]
    private static partial Regex PinData();

    [GeneratedRegex(@"/(?:search|place)/(" + Number + @")\s*,\s*(" + Number + @")(?:[/?]|$)")]
    private static partial Regex PathPair();

    [GeneratedRegex(@"@(" + Number + @"),(" + Number + ")")]
    private static partial Regex Centre();

    [GeneratedRegex(@"^(?:www\.|maps\.)?google\.(?:[a-z]{2,3}|co\.[a-z]{2}|com\.[a-z]{2})$")]
    private static partial Regex GoogleHost();

    private static readonly string[] QueryKeys = ["q", "query", "ll", "destination", "daddr", "center"];

    public static MapLocationResult Parse(string? text)
    {
        var input = text?.Trim() ?? "";
        if (input.Length == 0)
            return new(MapLocationStatus.Empty);
        if (input.Length > 2000)
            return new(MapLocationStatus.NoCoordinates);

        var plain = PlainPair().Match(input);
        if (plain.Success)
            return Checked(plain);

        if (!Uri.TryCreate(input, UriKind.Absolute, out var uri) || (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp))
            return new(MapLocationStatus.NoCoordinates);

        var host = uri.Host.ToLowerInvariant();
        if (host == "maps.app.goo.gl" || host == "goo.gl" || host == "g.co")
            return new(MapLocationStatus.ShortLink);
        if (!GoogleHost().IsMatch(host))
            return new(MapLocationStatus.NotGoogleMaps);

        // "%2C" -> ",", "+" -> " " so every form below reads the same.
        var path = Uri.UnescapeDataString(uri.AbsolutePath.Replace('+', ' '));
        var pin = PinData().Match(path);
        if (pin.Success)
            return Checked(pin);

        foreach (var (key, value) in QueryPairs(uri.Query))
        {
            if (!QueryKeys.Contains(key))
                continue;
            var pair = PlainPair().Match(value);
            if (pair.Success)
                return Checked(pair);
        }

        var inPath = PathPair().Match(path);
        if (inPath.Success)
            return Checked(inPath);

        var centre = Centre().Match(path);
        return centre.Success ? Checked(centre) : new(MapLocationStatus.NoCoordinates);
    }

    /// <summary>"lat, lng" with 6 decimals (about 10 cm), the form the profile page shows.</summary>
    public static string Format(double latitude, double longitude) =>
        string.Create(CultureInfo.InvariantCulture, $"{latitude:0.######}, {longitude:0.######}");

    private static IEnumerable<(string Key, string Value)> QueryPairs(string query)
    {
        foreach (var part in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var equals = part.IndexOf('=');
            if (equals <= 0)
                continue;
            yield return (Uri.UnescapeDataString(part[..equals]).ToLowerInvariant(),
                          Uri.UnescapeDataString(part[(equals + 1)..].Replace('+', ' ')));
        }
    }

    private static MapLocationResult Checked(Match match)
    {
        var latitude = double.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        var longitude = double.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
        if (latitude is < -90 or > 90 || longitude is < -180 or > 180)
            return new(MapLocationStatus.NoCoordinates);
        return new(MapLocationStatus.Found, Math.Round(latitude, 6), Math.Round(longitude, 6));
    }
}

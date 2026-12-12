namespace BarberBooking.Application.Settings.Profile;

/// <summary>
/// Links to the shop's social media pages. The website shows them as "Instagram", "Facebook", "TikTok": a link
/// with that label must really go to that network. So: https only (no javascript:/data:/http), no user name or
/// password part ("https://instagram.com@evil.example" has the host evil.example), no port, a host of that
/// network, and a path (the shop's page, not the network's home page).
/// Same rules in the dashboard (settings/profileRules.ts).
/// </summary>
public static class SocialLinks
{
    public const int MaxLength = 500;

    public static readonly string[] InstagramHosts = ["instagram.com", "www.instagram.com"];
    public static readonly string[] FacebookHosts = ["facebook.com", "www.facebook.com", "m.facebook.com", "web.facebook.com", "fb.com", "www.fb.com"];
    public static readonly string[] TikTokHosts = ["tiktok.com", "www.tiktok.com"];

    /// <summary>The link as it will be stored (normalised by Uri), or null when it is not acceptable.</summary>
    public static string? Normalize(string? text, IReadOnlyCollection<string> hosts)
    {
        var input = text?.Trim();
        if (string.IsNullOrEmpty(input) || input.Length > MaxLength)
            return null;
        if (!Uri.TryCreate(input, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps
            || uri.UserInfo.Length > 0
            || !uri.IsDefaultPort
            || !hosts.Contains(uri.Host.ToLowerInvariant())
            || uri.AbsolutePath.Trim('/').Length == 0)
            return null;
        var normalized = uri.AbsoluteUri;
        return normalized.Length <= MaxLength ? normalized : null;
    }
}

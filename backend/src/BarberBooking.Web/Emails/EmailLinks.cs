using BarberBooking.Infrastructure.Email;
using BarberBooking.Web.Site;
using Microsoft.Extensions.Options;

namespace BarberBooking.Web.Emails;

/// <summary>
/// Absolute links for emails: Email:BaseUrl, else Site:BaseUrl. Never the request's host (see
/// <see cref="EmailOptions.BaseUrl"/>); emails are also written where there is no request at all (reminders).
/// </summary>
public sealed class EmailLinks(IOptions<EmailOptions> email, IOptions<SiteOptions> site)
{
    public string BaseUrl => ResolveBaseUrl(email.Value, site.Value)
        ?? throw new InvalidOperationException("Set Email:BaseUrl or Site:BaseUrl: links in emails need the site's public address.");

    public string Absolute(string path) => BaseUrl + path;

    public static string? ResolveBaseUrl(EmailOptions email, SiteOptions site)
    {
        var value = !string.IsNullOrWhiteSpace(email.BaseUrl) ? email.BaseUrl : site.BaseUrl;
        return string.IsNullOrWhiteSpace(value) ? null : value.TrimEnd('/');
    }
}

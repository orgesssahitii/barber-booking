using BarberBooking.Application.Common;
using BarberBooking.Application.Common.Emails;
using BarberBooking.Application.Media;
using BarberBooking.Domain.Entities;
using BarberBooking.Infrastructure.Email;
using BarberBooking.Web.Localization;
using BarberBooking.Web.Site;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Web.Emails;

/// <summary>
/// Writes emails into the outbox (see <see cref="IEmailOutbox"/>). Rendering happens here, when the email is
/// queued: the stored subject and bodies are exactly what the customer receives, prices and times as they
/// were at that moment, and the sender needs no templates or shop data.
/// Lives in Web because the templates are Razor components here.
/// </summary>
public sealed class EmailOutbox(
    IApplicationDbContext db,
    IEnumerable<IEmailTemplate> templates,
    EmailRenderer renderer,
    EmailSecretProtector secrets,
    EmailLinks links,
    ShopBranding branding,
    TimeProvider clock) : IEmailOutbox
{
    private readonly Dictionary<int, ShopEmailInfo> _shops = [];

    public async Task<bool> QueueAsync(EmailRequest request, CancellationToken cancellationToken = default)
    {
        // Already queued in this unit of work, or earlier. The unique index is the final guard; callers that
        // can race on the same key (none today: booking changes run under the schedule locks) handle it.
        if (db.EmailMessages.Local.Any(m => m.IdempotencyKey == request.IdempotencyKey))
            return false;
        if (await db.EmailMessages.IgnoreQueryFilters([TenantFilter.Name])
                .AnyAsync(m => m.IdempotencyKey == request.IdempotencyKey, cancellationToken))
            return false;

        var template = templates.SingleOrDefault(t => t.ModelType == request.Model.GetType())
            ?? throw new InvalidOperationException($"No email template for {request.Model.GetType().Name}.");

        var language = SiteLanguage.FromCode(request.Language) ?? SiteLanguage.Default;
        var shop = await GetShopAsync(request.ShopId, cancellationToken);
        var rendered = await template.RenderAsync(request.Model, new EmailContext(shop, language, EmailTexts.For(language), links), renderer);

        var usesSecret = rendered.HtmlBody.Contains(EmailSecret.Placeholder, StringComparison.Ordinal)
            || rendered.TextBody.Contains(EmailSecret.Placeholder, StringComparison.Ordinal);
        if (usesSecret != request.Secret is not null)
            throw new InvalidOperationException($"Email {request.IdempotencyKey}: a secret must be given exactly when the template uses it.");

        var now = clock.GetUtcNow().UtcDateTime;
        db.EmailMessages.Add(new EmailMessage
        {
            ShopId = request.ShopId,
            Kind = request.Kind,
            IdempotencyKey = request.IdempotencyKey,
            Language = language.Code,
            ToAddress = request.ToAddress.Trim(),
            ToName = request.ToName,
            Subject = rendered.Subject,
            HtmlBody = rendered.HtmlBody,
            TextBody = rendered.TextBody,
            ProtectedSecret = request.Secret is null ? null : secrets.Protect(request.Secret),
            AttachmentFileName = request.Attachment?.FileName,
            AttachmentContentType = request.Attachment?.ContentType,
            AttachmentContent = request.Attachment?.Content,
            AppointmentId = request.AppointmentId,
            StaffId = request.StaffId,
            CreatedUtc = now,
            SendAfterUtc = request.SendAfterUtc ?? now,
            ExpiresUtc = request.ExpiresUtc
        });
        return true;
    }

    private async Task<ShopEmailInfo> GetShopAsync(int shopId, CancellationToken cancellationToken)
    {
        if (_shops.TryGetValue(shopId, out var cached))
            return cached;

        // Shop is the tenant directory (not filtered): emails are also written where no shop is "current".
        var shop = await db.Shops.AsNoTracking()
            .Where(s => s.Id == shopId)
            .Select(s => new { s.Id, s.Name, s.TimeZone, s.Address, s.Phone, s.Email, s.Latitude, s.Longitude })
            .SingleAsync(cancellationToken);

        // The uploaded logo as JPEG/PNG (not WebP: some email programs cannot show it).
        var images = await branding.GetAsync(shopId, cancellationToken);
        return _shops[shopId] = new ShopEmailInfo(shop.Id, shop.Name, shop.TimeZone, shop.Address, shop.Phone, shop.Email,
            ShopEmailInfo.MapsLink(shop.Name, shop.Address, shop.Latitude, shop.Longitude),
            BrandAssets.LogoFor(BrandAssets.ForEmail(images.Logo)));
    }
}

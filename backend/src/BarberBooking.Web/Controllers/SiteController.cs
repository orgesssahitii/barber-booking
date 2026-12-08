using BarberBooking.Application.Gallery.GetPublishedGallery;
using BarberBooking.Application.Shops.GetPublicShop;
using BarberBooking.Domain.Scheduling;
using BarberBooking.Web.Localization;
using BarberBooking.Web.Models;
using BarberBooking.Web.Site;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace BarberBooking.Web.Controllers;

/// <summary>
/// The public website. Every page has an Albanian and an English address (see SitePages); all content
/// comes from the database through Application queries.
/// </summary>
public sealed class SiteController(
    GetPublicShopHandler shops,
    GetPublishedGalleryHandler gallery,
    IOptions<SiteOptions> options,
    TimeProvider clock) : Controller
{
    private const int HomeGalleryCount = 6;

    private string ShopSlug => options.Value.ShopSlug;

    [HttpGetOrHead(SitePages.HomeSq)]
    [HttpGetOrHead(SitePages.HomeEn)]
    public async Task<IActionResult> Home(CancellationToken cancellationToken)
    {
        var site = await LoadSiteAsync(cancellationToken);
        var images = await gallery.HandleAsync(ShopSlug, HomeGalleryCount, cancellationToken);
        return View(new HomePageModel(site.Shop, site.Today, images));
    }

    [HttpGetOrHead(SitePages.ServicesSq)]
    [HttpGetOrHead(SitePages.ServicesEn)]
    public async Task<IActionResult> Services(CancellationToken cancellationToken) =>
        View(await LoadSiteAsync(cancellationToken));

    [HttpGetOrHead(SitePages.GallerySq)]
    [HttpGetOrHead(SitePages.GalleryEn)]
    public async Task<IActionResult> Gallery(CancellationToken cancellationToken)
    {
        var site = await LoadSiteAsync(cancellationToken);
        var images = await gallery.HandleAsync(ShopSlug, cancellationToken: cancellationToken);
        return View(new GalleryPageModel(site.Shop, site.Today, images));
    }

    [HttpGetOrHead(SitePages.ContactSq)]
    [HttpGetOrHead(SitePages.ContactEn)]
    public async Task<IActionResult> Contact(CancellationToken cancellationToken) =>
        View(await LoadSiteAsync(cancellationToken));

    [HttpGetOrHead(SitePages.BookingSq)]
    [HttpGetOrHead(SitePages.BookingEn)]
    public async Task<IActionResult> Booking(CancellationToken cancellationToken) =>
        View(await LoadSiteAsync(cancellationToken));

    /// <summary>
    /// Error page: target of UseExceptionHandler (no code) and of status-code pages (/error/404).
    /// Any HTTP method can be re-executed here, so no [HttpGet].
    /// </summary>
    [Route("/error/{code:int?}")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error(int? code) => View(code);

    private async Task<SitePageModel> LoadSiteAsync(CancellationToken cancellationToken)
    {
        var result = await shops.HandleAsync(ShopSlug, cancellationToken);
        if (!result.IsSuccess)
            throw new InvalidOperationException($"The shop '{ShopSlug}' configured in Site:ShopSlug was not found in the database.");

        var shop = result.Value;
        var today = ShopTime.LocalDate(clock.GetUtcNow().UtcDateTime, TimeZoneInfo.FindSystemTimeZoneById(shop.TimeZone));
        return new SitePageModel(shop, today);
    }
}

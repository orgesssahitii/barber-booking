using System.Text;
using System.Xml.Linq;
using BarberBooking.Web.Localization;
using BarberBooking.Web.Site;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace BarberBooking.Web.Controllers;

/// <summary>sitemap.xml and robots.txt, generated from SitePages so they never miss a page.</summary>
public sealed class SeoController(IOptions<SiteOptions> options) : Controller
{
    private static readonly XNamespace Sitemap = "http://www.sitemaps.org/schemas/sitemap/0.9";
    private static readonly XNamespace Xhtml = "http://www.w3.org/1999/xhtml";

    [HttpGetOrHead("/sitemap.xml")]
    [ResponseCache(Duration = 3600)]
    public IActionResult SitemapXml()
    {
        var urls = SitePages.AllPages.SelectMany(page => SiteLanguage.All.Select(language =>
            new XElement(Sitemap + "url",
                new XElement(Sitemap + "loc", Absolute(SitePages.Path(page, language))),
                // Every language version lists all versions, itself included (Google's hreflang rules).
                SiteLanguage.All.Select(alternate => new XElement(Xhtml + "link",
                    new XAttribute("rel", "alternate"),
                    new XAttribute("hreflang", alternate.Code),
                    new XAttribute("href", Absolute(SitePages.Path(page, alternate))))),
                new XElement(Xhtml + "link",
                    new XAttribute("rel", "alternate"),
                    new XAttribute("hreflang", "x-default"),
                    new XAttribute("href", Absolute(SitePages.Path(page, SiteLanguage.Default)))))));

        var document = new XDocument(
            new XDeclaration("1.0", "utf-8", null),
            new XElement(Sitemap + "urlset", new XAttribute(XNamespace.Xmlns + "xhtml", Xhtml), urls));

        return Content(document.Declaration + Environment.NewLine + document.Root, "application/xml", Encoding.UTF8);
    }

    [HttpGetOrHead("/robots.txt")]
    [ResponseCache(Duration = 3600)]
    public IActionResult RobotsTxt() => Content(
        $"""
        User-agent: *
        Disallow: /api/
        Disallow: /admin
        Disallow: /error

        Sitemap: {Absolute("/sitemap.xml")}
        """, "text/plain", Encoding.UTF8);

    private string Absolute(string path) => options.Value.AbsoluteUrl(Request, path);
}

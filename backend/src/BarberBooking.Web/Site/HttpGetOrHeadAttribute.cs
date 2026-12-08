using Microsoft.AspNetCore.Mvc.Routing;

namespace BarberBooking.Web.Site;

/// <summary>
/// Like [HttpGet(template)], but the action also answers HEAD. ASP.NET Core does not map HEAD to GET
/// actions on its own; uptime monitors and link checkers use HEAD. For HEAD the server runs the action
/// and sends the headers only (Kestrel drops the body).
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = true)]
public sealed class HttpGetOrHeadAttribute(string template)
    : HttpMethodAttribute(["GET", "HEAD"], template);

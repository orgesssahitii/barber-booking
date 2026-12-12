using BarberBooking.Infrastructure.Media;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;

namespace BarberBooking.Web.Media;

/// <summary>
/// Serves the local media folder under /media. Only the three types we write (.webp, .jpg, .png) with a fixed
/// Content-Type; anything else in the folder (e.g. a half-written ".part" file) is a 404. Files never change
/// (a new upload gets a new random folder), so browsers may keep them for a year. nosniff + a "nothing may run"
/// CSP: even if a file were not what it claims, a browser would not execute it.
/// With blob storage (Phase 4) this is skipped: the files come from the storage's own address.
/// </summary>
public static class MediaFiles
{
    public static IApplicationBuilder UseMediaFiles(this WebApplication app)
    {
        if (app.Services.GetService<LocalFileStorage>() is not { } storage)
            return app;

        var types = new FileExtensionContentTypeProvider(new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            [".webp"] = "image/webp",
            [".jpg"] = "image/jpeg",
            [".png"] = "image/png",
        });

        return app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new PhysicalFileProvider(storage.Root),
            RequestPath = app.Services.GetRequiredService<IOptions<MediaOptions>>().Value.PublicPath.TrimEnd('/'),
            ContentTypeProvider = types,
            ServeUnknownFileTypes = false,
            OnPrepareResponse = context =>
            {
                var headers = context.Context.Response.Headers;
                headers.CacheControl = "public, max-age=31536000, immutable";
                headers.XContentTypeOptions = "nosniff";
                headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
            },
        });
    }
}

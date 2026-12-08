namespace BarberBooking.Web.Frontend;

/// <summary>Where the React islands' scripts come from ("Vite" section in appsettings).</summary>
public sealed class ViteOptions
{
    public const string Section = "Vite";

    /// <summary>
    /// true: load scripts from the Vite dev server (hot reload; run <c>npm run dev</c> in frontend/).
    /// false: load the built files from wwwroot/app via manifest.json (<c>npm run build</c>).
    /// On in appsettings.Development.json only.
    /// </summary>
    public bool UseDevServer { get; set; }

    /// <summary>Address of the Vite dev server; must match server.port in frontend/vite.config.ts.</summary>
    public string DevServerUrl { get; set; } = "http://localhost:5173";

    /// <summary>Folder under wwwroot that <c>npm run build</c> writes to (Vite's base is /app/).</summary>
    public string BuildFolder { get; set; } = "app";
}

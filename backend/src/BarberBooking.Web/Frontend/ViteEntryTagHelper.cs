using System.Text;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Razor.TagHelpers;
using Microsoft.Extensions.Options;

namespace BarberBooking.Web.Frontend;

/// <summary>
/// <c>&lt;vite-entry name="booking" /&gt;</c> renders the script (and CSS) tags for a React island.
/// Development (Vite:UseDevServer = true): scripts straight from the Vite dev server, so edits show up
/// instantly (hot module replacement). Otherwise: the hashed files from wwwroot/app, looked up in the
/// build's manifest.json. If the frontend has not been built, an HTML comment is rendered instead and
/// the page keeps its server-rendered fallback content.
/// </summary>
[HtmlTargetElement("vite-entry", TagStructure = TagStructure.WithoutEndTag)]
public sealed class ViteEntryTagHelper(
    IOptions<ViteOptions> options,
    ViteManifest manifest,
    IHttpContextAccessor httpContextAccessor) : TagHelper
{
    /// <summary>Set per request once the dev-server client has been written, so two islands share it.</summary>
    private const string DevClientWrittenKey = "Vite.DevClientWritten";

    /// <summary>Entry name, as in frontend/vite.config.ts (src/entries/{name}.tsx).</summary>
    public required string Name { get; set; }

    public override void Process(TagHelperContext context, TagHelperOutput output)
    {
        output.TagName = null; // render only what we append, not a <vite-entry> element
        var html = options.Value.UseDevServer ? DevServerTags() : BuiltTags();
        output.Content.SetHtmlContent(html);
    }

    private string DevServerTags()
    {
        var server = options.Value.DevServerUrl.TrimEnd('/');
        var html = new StringBuilder();
        var items = httpContextAccessor.HttpContext?.Items;

        if (items is null || !items.ContainsKey(DevClientWrittenKey))
        {
            items?.Add(DevClientWrittenKey, true);
            // Vite's client opens a WebSocket to the dev server and swaps changed modules in place.
            html.AppendLine($"""<script type="module" src="{Attr(server)}/@vite/client"></script>""");
            // React Fast Refresh preamble: normally injected into index.html by @vitejs/plugin-react, but
            // the HTML here comes from ASP.NET Core, so we add it ourselves (see Vite's "Backend Integration").
            html.AppendLine($$"""
                <script type="module">
                import RefreshRuntime from "{{Attr(server)}}/@react-refresh";
                RefreshRuntime.injectIntoGlobalHook(window);
                window.$RefreshReg$ = () => {};
                window.$RefreshSig$ = () => (type) => type;
                window.__vite_plugin_react_preamble_installed__ = true;
                </script>
                """);
        }

        // In dev, CSS is imported by the entry and injected by Vite at runtime: no <link> needed.
        html.AppendLine($"""<script type="module" src="{Attr(server)}/{Attr(ViteManifest.EntrySource(Name))}"></script>""");
        return html.ToString();
    }

    private string BuiltTags()
    {
        var files = manifest.GetEntryFiles(Name);
        if (files is null)
            return $"<!-- Frontend entry '{HtmlEncoder.Default.Encode(Name)}' not built: run 'npm run build' in frontend/. -->";

        var pathBase = httpContextAccessor.HttpContext?.Request.PathBase.Value ?? "";
        string Url(string file) => Attr($"{pathBase}/{options.Value.BuildFolder}/{file}");

        // CSS first: a stylesheet before a module script delays the script until the CSS has loaded,
        // so the widget never flashes unstyled.
        var html = new StringBuilder();
        foreach (var css in files.Css)
            html.AppendLine($"""<link rel="stylesheet" href="{Url(css)}" />""");
        foreach (var chunk in files.Preloads)
            html.AppendLine($"""<link rel="modulepreload" href="{Url(chunk)}" />""");
        html.AppendLine($"""<script type="module" src="{Url(files.Script)}"></script>""");
        return html.ToString();
    }

    private static string Attr(string value) => HtmlEncoder.Default.Encode(value);
}

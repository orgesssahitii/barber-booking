using System.Text;
using BarberBooking.Web.Frontend;

namespace BarberBooking.IntegrationTests.Frontend;

/// <summary>Reading Vite's manifest.json (pure; no app or database needed).</summary>
public class ViteManifestTests
{
    private const string Manifest = """
        {
          "src/entries/booking.tsx": {
            "file": "assets/booking-abc.js", "name": "booking", "src": "src/entries/booking.tsx", "isEntry": true,
            "imports": ["_vendor-1.js"], "css": ["assets/booking-abc.css"]
          },
          "src/entries/admin.tsx": {
            "file": "assets/admin-def.js", "isEntry": true, "imports": ["_vendor-1.js", "_shared-2.js"]
          },
          "_vendor-1.js": { "file": "assets/vendor-111.js", "css": ["assets/vendor-111.css"] },
          "_shared-2.js": { "file": "assets/shared-222.js", "imports": ["_vendor-1.js"] }
        }
        """;

    private static Dictionary<string, ViteManifestChunk> Chunks() =>
        ViteManifest.Parse(new MemoryStream(Encoding.UTF8.GetBytes(Manifest)));

    [Fact]
    public void Entry_gets_its_script_its_css_and_the_css_and_preload_of_imported_chunks()
    {
        var files = ViteManifest.Resolve(Chunks(), "booking");

        Assert.NotNull(files);
        Assert.Equal("assets/booking-abc.js", files.Script);
        Assert.Equal(["assets/booking-abc.css", "assets/vendor-111.css"], files.Css);
        Assert.Equal(["assets/vendor-111.js"], files.Preloads);
    }

    [Fact]
    public void Chunks_imported_twice_are_listed_once()
    {
        var files = ViteManifest.Resolve(Chunks(), "admin");

        Assert.NotNull(files);
        Assert.Equal(["assets/vendor-111.js", "assets/shared-222.js"], files.Preloads);
        Assert.Equal(["assets/vendor-111.css"], files.Css);
    }

    [Fact]
    public void Unknown_entry_resolves_to_null()
    {
        Assert.Null(ViteManifest.Resolve(Chunks(), "missing"));
    }
}

using System.Text.Json;
using Microsoft.Extensions.Options;

namespace BarberBooking.Web.Frontend;

/// <summary>
/// Reads wwwroot/app/manifest.json, written by <c>npm run build</c>. The manifest maps each entry's
/// source file (e.g. "src/entries/booking.tsx") to its built, content-hashed files
/// ("assets/booking-yY9E5vuz.js" + CSS + shared chunks). Hashed names change whenever the content
/// changes, so browsers can cache them forever. Cached in memory and re-read when the file changes.
/// </summary>
public sealed class ViteManifest(IWebHostEnvironment environment, IOptions<ViteOptions> options, ILogger<ViteManifest> logger)
{
    private readonly Lock _lock = new();
    private Dictionary<string, ViteManifestChunk>? _chunks;
    private DateTime _loadedWriteTimeUtc;

    /// <summary>The source path of an entry, by convention: name "booking" -> src/entries/booking.tsx.</summary>
    public static string EntrySource(string entryName) => $"src/entries/{entryName}.tsx";

    /// <summary>
    /// The tags an entry needs, in order: its CSS, preloads for shared chunks, the entry script.
    /// Null when the manifest or the entry is missing (frontend not built).
    /// </summary>
    public ViteEntryFiles? GetEntryFiles(string entryName) =>
        Load() is { } chunks ? Resolve(chunks, entryName) : null;

    /// <summary>Follows the entry's imports (shared chunks) recursively and collects their files.</summary>
    public static ViteEntryFiles? Resolve(IReadOnlyDictionary<string, ViteManifestChunk> chunks, string entryName)
    {
        if (!chunks.TryGetValue(EntrySource(entryName), out var entry))
            return null;

        var css = new List<string>();
        var preloads = new List<string>();
        var visited = new HashSet<string>();

        void Collect(ViteManifestChunk chunk)
        {
            foreach (var file in chunk.Css ?? []) if (!css.Contains(file)) css.Add(file);
            foreach (var import in chunk.Imports ?? [])
            {
                if (!visited.Add(import) || !chunks.TryGetValue(import, out var imported)) continue;
                preloads.Add(imported.File);
                Collect(imported);
            }
        }

        Collect(entry);
        return new ViteEntryFiles(entry.File, css, preloads);
    }

    private Dictionary<string, ViteManifestChunk>? Load()
    {
        var path = Path.Combine(environment.WebRootPath, options.Value.BuildFolder, "manifest.json");
        var writeTime = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;

        lock (_lock)
        {
            if (_chunks is not null && writeTime == _loadedWriteTimeUtc)
                return _chunks;

            if (writeTime == DateTime.MinValue)
            {
                logger.LogWarning("Frontend build not found at {ManifestPath}; run 'npm run build' in frontend/", path);
                _chunks = null;
                return null;
            }

            using var stream = File.OpenRead(path);
            _chunks = Parse(stream);
            _loadedWriteTimeUtc = writeTime;
            return _chunks;
        }
    }

    public static Dictionary<string, ViteManifestChunk> Parse(Stream json) =>
        JsonSerializer.Deserialize<Dictionary<string, ViteManifestChunk>>(json, JsonOptions) ?? [];

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
}

/// <summary>One entry of Vite's manifest.json (only the fields used here).</summary>
public sealed record ViteManifestChunk(string File, IReadOnlyList<string>? Css, IReadOnlyList<string>? Imports);

/// <summary>Built files of one entry, relative to the build folder.</summary>
public sealed record ViteEntryFiles(string Script, IReadOnlyList<string> Css, IReadOnlyList<string> Preloads);

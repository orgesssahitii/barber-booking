namespace BarberBooking.Application.Common.Files;

/// <summary>
/// Where uploaded (processed) files live. Keys are paths we generate ourselves ("shops/1/images/3f2a…/960.webp"),
/// never names from a user. Today: a local folder served under /media (Infrastructure LocalFileStorage).
/// Phase 4 can add an Azure Blob Storage implementation: key = blob name, PublicUrl = the container's (or CDN's)
/// address + key. Files are written once and never changed (a new upload gets a new random folder), so they can
/// be cached for a year.
/// </summary>
public interface IFileStorage
{
    Task SaveAsync(string key, ReadOnlyMemory<byte> content, string contentType, CancellationToken cancellationToken = default);

    /// <summary>Removes the file; a missing file is not an error.</summary>
    Task DeleteAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>The address browsers load the file from: "/media/…" locally, an absolute URL for blob storage.</summary>
    string PublicUrl(string key);
}

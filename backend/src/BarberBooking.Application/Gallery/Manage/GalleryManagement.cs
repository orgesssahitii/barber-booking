using System.Globalization;
using BarberBooking.Application.Common;
using BarberBooking.Application.Media;
using BarberBooking.Application.Settings;
using BarberBooking.Domain.Entities;
using BarberBooking.Domain.Enums;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Gallery.Manage;

/// <summary>
/// A gallery photo as the owner sees it. Url/Srcset show the photo (Srcset empty for the static placeholders);
/// UploadedBy = the uploader's staff name, PeoplePermissionConfirmedUtc = when they confirmed permission from the
/// people shown.
/// </summary>
public sealed record GalleryItemDto(
    int Id,
    string Url,
    string Srcset,
    int? Width,
    int? Height,
    string? Caption,
    string? CaptionEn,
    int? DepartmentId,
    bool IsPublished,
    int SortOrder,
    DateTime CreatedUtc,
    string? UploadedBy,
    DateTime? PeoplePermissionConfirmedUtc);

public sealed record UpdateGalleryItemCommand(string? Caption, string? CaptionEn, int? DepartmentId, bool IsPublished);

public sealed class UpdateGalleryItemValidator : AbstractValidator<UpdateGalleryItemCommand>
{
    public const int MaxCaption = 300;   // = the DB columns

    public UpdateGalleryItemValidator()
    {
        RuleFor(c => (c.Caption ?? "").Trim()).MaximumLength(MaxCaption).OverridePropertyName("caption");
        RuleFor(c => (c.CaptionEn ?? "").Trim()).MaximumLength(MaxCaption).OverridePropertyName("captionEn");
    }
}

/// <summary>
/// The owner's gallery: upload (only with the people-in-the-photo permission confirmed), caption, department,
/// published, order, delete. New uploads start hidden: the owner adds the caption (which is also the photo's
/// alt text) and checks the photo before it goes on the website; a wrong photo is never public by accident.
/// Every change is audited (GalleryImage + UploadedImage rows), including who uploaded what and when the
/// permission was confirmed. Last save wins (one owner edits a gallery; no conflict screen).
/// </summary>
public sealed class GalleryHandler(
    IApplicationDbContext db,
    ICurrentShop currentShop,
    ICurrentUser currentUser,
    ImageUploads uploads,
    MediaUrls urls,
    IValidator<UpdateGalleryItemCommand> validator,
    TimeProvider clock)
{
    public async Task<IReadOnlyList<GalleryItemDto>> ListAsync(CancellationToken cancellationToken = default)
    {
        // Tenant filter: this shop's photos only.
        var rows = await db.GalleryImages.AsNoTracking()
            .Include(g => g.UploadedImage)
            .OrderBy(g => g.SortOrder).ThenBy(g => g.Id)
            .ToListAsync(cancellationToken);
        var names = await UploaderNamesAsync(cancellationToken);
        return rows.Select(g => Describe(g, names)).ToList();
    }

    public async Task<Result<GalleryItemDto>> UploadAsync(
        Stream content, bool peoplePermission, int? departmentId, CancellationToken cancellationToken = default)
    {
        // Checked before the file is even read: no photo of people is stored without the owner's confirmation.
        if (!peoplePermission)
        {
            return SettingsChanges.FieldError("gallery.permission_required", "peoplePermission",
                "Confirm that you have permission from the people shown in the photo.");
        }
        if (departmentId is { } id && !await db.Departments.AnyAsync(d => d.Id == id, cancellationToken))
            return SettingsChanges.FieldError("gallery.unknown_department", "departmentId", "Unknown department.");

        var now = clock.GetUtcNow().UtcDateTime;
        var nextOrder = (await db.GalleryImages.MaxAsync(g => (int?)g.SortOrder, cancellationToken) ?? 0) + 1;
        GalleryImage? entry = null;
        var uploaded = await uploads.UploadAsync(ImagePurpose.Gallery, content, image =>
        {
            entry = new GalleryImage
            {
                ShopId = image.ShopId,
                UploadedImage = image,
                DepartmentId = departmentId,
                SortOrder = nextOrder,
                IsPublished = false,
                CreatedUtc = now,
                CreatedBy = currentUser.UserId,
                PeoplePermissionConfirmedUtc = now,
            };
            db.GalleryImages.Add(entry);
        }, cancellationToken);
        if (!uploaded.IsSuccess)
            return uploaded.Error!;

        return Describe(entry!, await UploaderNamesAsync(cancellationToken));
    }

    public async Task<Result<GalleryItemDto>> UpdateAsync(int id, UpdateGalleryItemCommand command, CancellationToken cancellationToken = default)
    {
        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
            return validation.ToError("gallery.invalid");

        var entry = await db.GalleryImages.Include(g => g.UploadedImage).SingleOrDefaultAsync(g => g.Id == id, cancellationToken);
        if (entry is null)
            return NotFound();
        if (command.DepartmentId is { } departmentId && !await db.Departments.AnyAsync(d => d.Id == departmentId, cancellationToken))
            return SettingsChanges.FieldError("gallery.unknown_department", "departmentId", "Unknown department.");

        entry.Caption = SettingsChanges.Clean(command.Caption);
        entry.CaptionEn = SettingsChanges.Clean(command.CaptionEn);
        entry.DepartmentId = command.DepartmentId;
        entry.IsPublished = command.IsPublished;
        await db.SaveChangesAsync(cancellationToken);
        return Describe(entry, await UploaderNamesAsync(cancellationToken));
    }

    /// <summary>
    /// The whole order at once: <paramref name="ids"/> must be exactly this shop's gallery (each once). A list
    /// made from an old page (a photo added or deleted meanwhile) is refused, so nothing gets lost or doubled.
    /// </summary>
    public async Task<Result<GalleryItemDto[]>> ReorderAsync(IReadOnlyList<int> ids, CancellationToken cancellationToken = default)
    {
        var entries = await db.GalleryImages.ToListAsync(cancellationToken);
        if (ids.Count != entries.Count || ids.Distinct().Count() != ids.Count || !entries.All(e => ids.Contains(e.Id)))
        {
            return Error.Validation("gallery.order_mismatch", "The request is not valid.", new Dictionary<string, string[]>
            {
                ["ids"] = ["The list must contain every photo of the gallery once. Reload the page and try again."],
            });
        }

        var position = ids.Select((id, index) => (id, index)).ToDictionary(p => p.id, p => p.index + 1);
        foreach (var entry in entries)
            entry.SortOrder = position[entry.Id];
        await db.SaveChangesAsync(cancellationToken);
        return (await ListAsync(cancellationToken)).ToArray();
    }

    /// <summary>Deletes the entry and its uploaded image (row, then files).</summary>
    public async Task<Result<bool>> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var entry = await db.GalleryImages.Include(g => g.UploadedImage).SingleOrDefaultAsync(g => g.Id == id, cancellationToken);
        if (entry is null)
            return NotFound();

        var image = entry.UploadedImage;
        db.GalleryImages.Remove(entry);
        if (image is not null)
            db.UploadedImages.Remove(image);
        await db.SaveChangesAsync(cancellationToken);
        if (image is not null)
            await uploads.DeleteFilesAsync(image);
        return true;
    }

    private static Error NotFound() => Error.NotFound("gallery.not_found", "Photo not found.");

    /// <summary>Identity user id (as stored in CreatedBy) → staff name, for "uploaded by".</summary>
    private async Task<Dictionary<string, string>> UploaderNamesAsync(CancellationToken cancellationToken) =>
        (await db.Staff.AsNoTracking()
            .Where(s => s.UserId != null)
            .Select(s => new { s.UserId, s.DisplayName })
            .ToListAsync(cancellationToken))
        .ToDictionary(s => s.UserId!.Value.ToString(CultureInfo.InvariantCulture), s => s.DisplayName);

    private GalleryItemDto Describe(GalleryImage g, Dictionary<string, string> names)
    {
        var image = g.UploadedImage is null ? null : urls.Describe(g.UploadedImage);
        return new GalleryItemDto(
            g.Id,
            image?.Url ?? g.Url ?? "",
            image?.Srcset ?? "",
            image?.Width,
            image?.Height,
            g.Caption,
            g.CaptionEn,
            g.DepartmentId,
            g.IsPublished,
            g.SortOrder,
            g.CreatedUtc,
            g.CreatedBy is { } by && names.TryGetValue(by, out var name) ? name : null,
            g.PeoplePermissionConfirmedUtc);
    }
}

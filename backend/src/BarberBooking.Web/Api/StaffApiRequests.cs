using System.Globalization;
using BarberBooking.Domain.Enums;

namespace BarberBooking.Web.Api;

public sealed record StaffMeDto(int UserId, string? Email, string DisplayName, string Role, int ShopId, int StaffId, string? Language);

public sealed record AntiforgeryTokenDto(string Token, string HeaderName);

public sealed record SetLanguageRequest(string? Language);

/// <summary>Nullable so a missing field is a validation error instead of silently 0.</summary>
public sealed record UpdateShopSettingsRequest(int? SlotIntervalMinutes, int? CancellationCutoffHours);

/// <summary>
/// Quick add. startLocal = the shop's wall-clock time, "2027-06-08T10:00". source: Phone (default), Instagram, WalkIn.
/// overrideWarnings: true after the user confirmed a 409 booking.needs_confirmation.
/// </summary>
public sealed record QuickAddRequest(
    string? CustomerPhone,
    string? CustomerName,
    int? ServiceId,
    int? StaffId,
    string? StartLocal,
    BookingSource? Source,
    string? Notes,
    bool OverrideWarnings = false);

/// <summary>Either status, or startLocal and/or staffId. rowVersion as received with the appointment.</summary>
public sealed record UpdateAppointmentRequest(
    byte[]? RowVersion,
    AppointmentStatus? Status,
    int? StaffId,
    string? StartLocal,
    bool OverrideWarnings = false);

public sealed record AddTimeOffRequest(int? StaffId, string? StartLocal, string? EndLocal, string? Reason);

/// <summary>Parsing of the dashboard's date/time strings: wall-clock time of the shop, no offset.</summary>
public static class StaffApiFormats
{
    private static readonly string[] LocalFormats = ["yyyy-MM-dd'T'HH:mm", "yyyy-MM-dd'T'HH:mm:ss"];

    public static bool TryParseLocal(string? text, out DateTime wallClock) =>
        DateTime.TryParseExact(text, LocalFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out wallClock);

    public static bool TryParseDate(string? text, out DateOnly date) =>
        DateOnly.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    public static IResult Invalid(string field, string message) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [message] },
            extensions: new Dictionary<string, object?> { ["code"] = "request.invalid" });
}

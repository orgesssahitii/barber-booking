using BarberBooking.Application.Common;

namespace BarberBooking.Application.Settings;

/// <summary>Shared bits of the owner's settings use cases.</summary>
public static class SettingsChanges
{
    /// <summary>Open dashboards reload their calendar setup (services, staff, hours). No details in the event.</summary>
    public static Task NotifySetupChangedAsync(this ICalendarNotifier notifier, int shopId, CancellationToken cancellationToken) =>
        notifier.NotifyAsync(new CalendarChange(shopId, CalendarChangeKinds.SetupChanged, [], []), cancellationToken);

    /// <summary>Trimmed text, or null when nothing is left (optional fields).</summary>
    public static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();

    public static Error FieldError(string code, string field, string message) =>
        Error.Validation(code, "The request is not valid.", new Dictionary<string, string[]> { [field] = [message] });
}

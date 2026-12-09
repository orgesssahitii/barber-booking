namespace BarberBooking.Application.Common;

/// <summary>
/// Serialises writers to the same staff member's day. Opens a database transaction on the shared
/// DbContext and takes an exclusive application lock per resource name, held until commit/dispose.
/// Every code path that creates or moves an appointment must take the matching locks first.
/// </summary>
public interface IScheduleLock
{
    /// <summary>
    /// Begins a transaction and takes the locks in the order given (callers pass a stable order to avoid
    /// deadlocks). Returns null if a lock could not be taken within the timeout.
    /// </summary>
    Task<IScheduleLockScope?> AcquireAsync(IReadOnlyList<string> resources, CancellationToken cancellationToken = default);
}

public interface IScheduleLockScope : IAsyncDisposable
{
    /// <summary>Commits the transaction and releases the locks. Disposing without commit rolls back.</summary>
    Task CommitAsync(CancellationToken cancellationToken = default);
}

/// <summary>Lock resource names, so every writer uses exactly the same strings.</summary>
public static class ScheduleLockKeys
{
    public static string StaffDay(int staffId, DateOnly localDate) => $"staff:{staffId}:{localDate:yyyy-MM-dd}";

    public static string Customer(int shopId, string normalizedPhone) => $"customer:{shopId}:{normalizedPhone}";

    /// <summary>
    /// Staff-day locks for several days (a move to another day, a time off over a week): ordered by date, then
    /// staff. The single-day helpers below produce the same order, so all writers agree (no deadlocks).
    /// </summary>
    public static IReadOnlyList<string> ForStaffDays(IEnumerable<(int StaffId, DateOnly LocalDate)> staffDays) =>
        [.. staffDays.Distinct().OrderBy(d => d.LocalDate).ThenBy(d => d.StaffId).Select(d => StaffDay(d.StaffId, d.LocalDate))];

    /// <summary>Staff-day locks in ascending staff order (one global order = no deadlocks).</summary>
    public static IReadOnlyList<string> ForStaffDays(IEnumerable<int> staffIds, DateOnly localDate) =>
        [.. staffIds.Distinct().Order().Select(id => StaffDay(id, localDate))];

    /// <summary>
    /// Staff-day locks in ascending staff order, then the customer lock (one global order = no deadlocks).
    /// No phone (a walk-in without one) = no customer lock: such a booking always creates its own customer,
    /// so there is nobody to find-or-create twice.
    /// </summary>
    public static IReadOnlyList<string> ForBooking(IEnumerable<int> staffIds, DateOnly localDate, int shopId, string? normalizedPhone) =>
        normalizedPhone is null
            ? [.. staffIds.Distinct().Order().Select(id => StaffDay(id, localDate))]
            : [.. staffIds.Distinct().Order().Select(id => StaffDay(id, localDate)), Customer(shopId, normalizedPhone)];
}

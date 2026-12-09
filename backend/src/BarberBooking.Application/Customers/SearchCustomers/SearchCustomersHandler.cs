using BarberBooking.Application.Calendar.Common;
using BarberBooking.Application.Common;
using BarberBooking.Domain.Enums;
using BarberBooking.Domain.Scheduling;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Customers.SearchCustomers;

public sealed record CustomerSearchResultDto(
    int Id, string Name, string Phone, int NoShowCount, DateTimeOffset? LastVisitLocal, string? Notes);

/// <summary>
/// Autocomplete for quick add: by part of the name, or by at least 3 digits of the phone number. Phone
/// numbers are stored as +383..., so "044 123" is searched as "44123" (the national 0 dropped).
/// Most recent customers first, at most 10.
/// </summary>
public sealed class SearchCustomersHandler(IApplicationDbContext db, StaffAppointments appointments, TimeProvider clock)
{
    public const int MaxResults = 10;

    public async Task<IReadOnlyList<CustomerSearchResultDto>> HandleAsync(string? search, CancellationToken cancellationToken = default)
    {
        var term = search?.Trim() ?? "";
        if (term.Length < 2)
            return [];

        var digits = new string(term.Where(char.IsAsciiDigit).ToArray()).TrimStart('0');
        var searchPhone = digits.Length >= 3;
        var nowUtc = clock.GetUtcNow().UtcDateTime;

        // A visit = a past appointment that was not cancelled or missed.
        var rows = await db.Customers.AsNoTracking()
            // Customers without a phone (walk-ins) are never picked again: each such visit is its own customer.
            .Where(c => c.Phone != null)
            .Where(c => c.Name.Contains(term) || (searchPhone && c.Phone!.Contains(digits)))
            .Select(c => new
            {
                c.Id, c.Name, Phone = c.Phone!, c.NoShowCount, c.Notes,
                LastVisitUtc = c.Appointments
                    .Where(a => a.StartUtc < nowUtc && (a.Status == AppointmentStatus.Booked || a.Status == AppointmentStatus.Completed))
                    .Max(a => (DateTime?)a.StartUtc)
            })
            .OrderByDescending(c => c.LastVisitUtc)
            .ThenBy(c => c.Name)
            .Take(MaxResults)
            .ToListAsync(cancellationToken);

        if (rows.Count == 0)
            return [];
        var timeZone = await appointments.ShopTimeZoneAsync(cancellationToken);
        return rows.Select(r => new CustomerSearchResultDto(r.Id, r.Name, r.Phone, r.NoShowCount,
            r.LastVisitUtc is { } utc ? ShopTime.ToLocal(utc, timeZone) : null, r.Notes)).ToList();
    }
}

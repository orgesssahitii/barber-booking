using BarberBooking.Application.Calendar.Common;
using BarberBooking.Application.Common;
using BarberBooking.Domain.Enums;
using BarberBooking.Domain.Scheduling;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Calendar.TimeOff;

public sealed record TimeOffDto(int Id, int StaffId, DateTimeOffset StartLocal, DateTimeOffset EndLocal, string? Reason)
{
    /// <summary>May the current user remove it? Filled in by the Web layer.</summary>
    public bool CanEdit { get; init; }
}

/// <summary>The new time off and the booked appointments inside it (still booked: staff decide what to do with them).</summary>
public sealed record AddTimeOffResult(TimeOffDto TimeOff, IReadOnlyList<StaffAppointmentDto> AffectedAppointments);

public sealed record AddTimeOffCommand(int StaffId, DateTime StartLocal, DateTime EndLocal, string? Reason);

public sealed class AddTimeOffCommandValidator : AbstractValidator<AddTimeOffCommand>
{
    public const int MaxDays = 31;

    public AddTimeOffCommandValidator()
    {
        RuleFor(c => c.StaffId).GreaterThan(0).OverridePropertyName("staffId");
        RuleFor(c => c.EndLocal)
            .GreaterThan(c => c.StartLocal).WithMessage("The end must be after the start.")
            .Must((c, end) => end - c.StartLocal <= TimeSpan.FromDays(MaxDays)).WithMessage($"At most {MaxDays} days at a time.")
            .OverridePropertyName("endLocal");
        RuleFor(c => c.Reason).MaximumLength(200).OverridePropertyName("reason");
    }
}

/// <summary>Time off for the calendar: list, add, remove. Shop isolation through the query filters.</summary>
public sealed class TimeOffHandlers(
    IApplicationDbContext db,
    StaffAppointments appointments,
    IScheduleLock scheduleLock,
    ICalendarNotifier notifier,
    ICurrentShop currentShop,
    IValidator<AddTimeOffCommand> validator)
{
    /// <summary>Time off overlapping the local dates From..To (inclusive).</summary>
    public async Task<Result<IReadOnlyList<TimeOffDto>>> ListAsync(DateOnly from, DateOnly to, int? staffId, CancellationToken cancellationToken)
    {
        if (to < from || to.DayNumber - from.DayNumber >= 42)
        {
            return Error.Validation("calendar.invalid_range", "'to' must be on or after 'from', at most 42 days.",
                new Dictionary<string, string[]> { ["to"] = ["Use a range of 1 to 42 days."] });
        }

        var timeZone = await appointments.ShopTimeZoneAsync(cancellationToken);
        var fromUtc = ShopTime.DayInUtc(from, timeZone).StartUtc;
        var toUtc = ShopTime.DayInUtc(to, timeZone).EndUtc;
        var query = db.TimeOffs.AsNoTracking().Where(t => t.StartUtc < toUtc && t.EndUtc > fromUtc);
        if (staffId is { } id)
            query = query.Where(t => t.StaffId == id);

        var rows = await query.OrderBy(t => t.StartUtc).ToListAsync(cancellationToken);
        return rows.Select(t => ToDto(t, timeZone)).ToList();
    }

    public async Task<TimeOffDto?> FindAsync(int id, CancellationToken cancellationToken)
    {
        var row = await db.TimeOffs.AsNoTracking().SingleOrDefaultAsync(t => t.Id == id, cancellationToken);
        return row is null ? null : ToDto(row, await appointments.ShopTimeZoneAsync(cancellationToken));
    }

    /// <summary>
    /// Takes the staff-day locks for every day it covers, so an online booking cannot slip into the time off
    /// while it is being added (and the list of affected appointments is complete).
    /// </summary>
    public async Task<Result<AddTimeOffResult>> AddAsync(AddTimeOffCommand command, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
            return validation.ToError("timeoff.invalid_request");

        if (!await db.Staff.AnyAsync(s => s.Id == command.StaffId, cancellationToken))
            return Error.NotFound("staff.not_found", $"Staff member {command.StaffId} was not found.");

        var timeZone = await appointments.ShopTimeZoneAsync(cancellationToken);
        var startUtc = ShopTime.ToUtc(command.StartLocal, timeZone);
        var endUtc = ShopTime.ToUtc(command.EndLocal, timeZone);

        var firstDay = DateOnly.FromDateTime(command.StartLocal);
        var lastDay = DateOnly.FromDateTime(command.EndLocal.AddTicks(-1));   // ending at midnight = the day before
        var days = Enumerable.Range(0, lastDay.DayNumber - firstDay.DayNumber + 1).Select(i => (command.StaffId, firstDay.AddDays(i)));

        await using var scope = await scheduleLock.AcquireAsync(ScheduleLockKeys.ForStaffDays(days), cancellationToken);
        if (scope is null)
            return Error.Conflict("booking.busy", "The schedule is busy right now. Please try again.");

        var timeOff = new Domain.Entities.TimeOff
        {
            StaffId = command.StaffId,
            StartUtc = startUtc,
            EndUtc = endUtc,
            Reason = string.IsNullOrWhiteSpace(command.Reason) ? null : command.Reason.Trim()
        };
        db.TimeOffs.Add(timeOff);
        await db.SaveChangesAsync(cancellationToken);
        await scope.CommitAsync(cancellationToken);

        var affected = await appointments.LoadAsync(db.Appointments
            .Where(a => a.StaffId == command.StaffId && a.Status == AppointmentStatus.Booked && a.StartUtc < endUtc && a.EndUtc > startUtc)
            .OrderBy(a => a.StartUtc), cancellationToken);

        await NotifyAsync(command.StaffId, firstDay, lastDay, cancellationToken);
        return new AddTimeOffResult(ToDto(timeOff, timeZone), affected);
    }

    /// <summary>Removing time off only frees time, so no lock is needed.</summary>
    public async Task<Result<bool>> DeleteAsync(int id, CancellationToken cancellationToken)
    {
        var timeOff = await db.TimeOffs.SingleOrDefaultAsync(t => t.Id == id, cancellationToken);
        if (timeOff is null)
            return NotFound();

        var timeZone = await appointments.ShopTimeZoneAsync(cancellationToken);
        db.TimeOffs.Remove(timeOff);
        await db.SaveChangesAsync(cancellationToken);

        await NotifyAsync(timeOff.StaffId, ShopTime.LocalDate(timeOff.StartUtc, timeZone),
            ShopTime.LocalDate(timeOff.EndUtc.AddTicks(-1), timeZone), cancellationToken);
        return true;
    }

    public static Error NotFound() => Error.NotFound("timeoff.not_found", "Time off not found.");

    private Task NotifyAsync(int staffId, DateOnly firstDay, DateOnly lastDay, CancellationToken cancellationToken) =>
        notifier.NotifyAsync(new CalendarChange(currentShop.RequiredShopId(), CalendarChangeKinds.TimeOffChanged, [staffId],
            [.. Enumerable.Range(0, lastDay.DayNumber - firstDay.DayNumber + 1).Select(firstDay.AddDays)]), cancellationToken);

    private static TimeOffDto ToDto(Domain.Entities.TimeOff t, TimeZoneInfo timeZone) =>
        new(t.Id, t.StaffId, ShopTime.ToLocal(t.StartUtc, timeZone), ShopTime.ToLocal(t.EndUtc, timeZone), t.Reason);
}

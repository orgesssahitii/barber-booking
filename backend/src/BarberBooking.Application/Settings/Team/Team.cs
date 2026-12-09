using System.Text.RegularExpressions;
using BarberBooking.Application.Common;
using BarberBooking.Domain.Entities;
using BarberBooking.Domain.Enums;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Settings.Team;

public sealed record ShiftDto(DayOfWeek DayOfWeek, TimeOnly StartTime, TimeOnly EndTime);

public enum LoginStatus
{
    /// <summary>No login yet: the staff member cannot use the dashboard.</summary>
    None,
    /// <summary>A set-password link was created and is still valid.</summary>
    Invited,
    /// <summary>The login has a password.</summary>
    Active
}

/// <summary>
/// The login side of a staff member. InvitationExpiresUtc is set while a link is open (also for an active login:
/// then it is a "new password" link).
/// </summary>
public sealed record StaffLoginDto(LoginStatus Status, string? Email, DateTime? InvitationExpiresUtc);

public sealed record SettingsStaffDto(
    int Id,
    string DisplayName,
    StaffRole Role,
    string Color,
    bool IsActive,
    IReadOnlyList<int> DepartmentIds,
    IReadOnlyList<int> ServiceIds,
    IReadOnlyList<ShiftDto> WorkingHours,
    StaffLoginDto Login,
    bool IsCurrentUser);

public sealed record SaveStaffCommand(
    string? DisplayName,
    StaffRole Role,
    string? Color,
    bool IsActive,
    IReadOnlyList<int> DepartmentIds,
    IReadOnlyList<int> ServiceIds,
    IReadOnlyList<ShiftDto> WorkingHours)
{
    public SaveStaffCommand Cleaned() => this with
    {
        DisplayName = SettingsChanges.Clean(DisplayName),
        Color = SettingsChanges.Clean(Color)?.ToUpperInvariant(),
        DepartmentIds = DepartmentIds.Distinct().ToList(),
        ServiceIds = ServiceIds.Distinct().ToList(),
        WorkingHours = WorkingHours.OrderBy(w => w.DayOfWeek).ThenBy(w => w.StartTime).ToList()
    };
}

public sealed partial class SaveStaffCommandValidator : AbstractValidator<SaveStaffCommand>
{
    public const int MaxShiftsPerDay = 4;

    public SaveStaffCommandValidator()
    {
        RuleFor(c => c.DisplayName).NotEmpty().MaximumLength(100).OverridePropertyName("displayName");
        RuleFor(c => c.Role).IsInEnum().OverridePropertyName("role");
        RuleFor(c => c.Color).NotEmpty().Matches(HexColor()).WithMessage("Use a colour like #2563EB.")
            .OverridePropertyName("color");

        RuleForEach(c => c.WorkingHours).ChildRules(shift =>
        {
            shift.RuleFor(s => s.DayOfWeek).IsInEnum();
            shift.RuleFor(s => s.EndTime).GreaterThan(s => s.StartTime).WithMessage("A shift must end after it starts.");
            shift.RuleFor(s => s).Must(s => OnFiveMinuteGrid(s.StartTime) && OnFiveMinuteGrid(s.EndTime))
                .WithMessage("Use times in steps of 5 minutes.");
        }).OverridePropertyName("workingHours");

        RuleFor(c => c.WorkingHours)
            .Must(shifts => shifts.GroupBy(s => s.DayOfWeek).All(day => day.Count() <= MaxShiftsPerDay))
            .WithMessage($"At most {MaxShiftsPerDay} shifts per day.")
            .Must(NoOverlaps).WithMessage("Shifts on the same day must not overlap.")
            .OverridePropertyName("workingHours");
    }

    public static bool OnFiveMinuteGrid(TimeOnly time) => time.Second == 0 && time.Millisecond == 0 && time.Minute % 5 == 0;

    /// <summary>Sorted by start, each shift must start at or after the previous one's end.</summary>
    private static bool NoOverlaps(IReadOnlyList<ShiftDto> shifts) =>
        shifts.GroupBy(s => s.DayOfWeek).All(day =>
        {
            var ordered = day.OrderBy(s => s.StartTime).ToList();
            return ordered.Zip(ordered.Skip(1)).All(pair => pair.Second.StartTime >= pair.First.EndTime);
        });

    [GeneratedRegex("^#[0-9A-F]{6}$")]
    private static partial Regex HexColor();
}

/// <summary>
/// Staff in the owner's settings. Nobody is ever deleted (appointments and the audit trail point at them):
/// a person who leaves is deactivated, which also blocks their login.
/// Two guard rails: the owner cannot change their own role or deactivate themselves (no shop without an owner),
/// and nobody is deactivated while future bookings still wait in their column.
/// </summary>
public sealed class TeamHandler(
    IApplicationDbContext db,
    ICurrentShop currentShop,
    ICurrentUser currentUser,
    IStaffLogins logins,
    IValidator<SaveStaffCommand> validator,
    ICalendarNotifier notifier,
    TimeProvider clock)
{
    public async Task<IReadOnlyList<SettingsStaffDto>> ListAsync(CancellationToken cancellationToken = default) =>
        await LoadAsync(db.Staff.OrderByDescending(s => s.IsActive).ThenBy(s => s.Id), cancellationToken);

    public async Task<Result<SettingsStaffDto>> CreateAsync(SaveStaffCommand command, CancellationToken cancellationToken = default)
    {
        var staff = new Staff { ShopId = currentShop.RequiredShopId() };
        var error = await ApplyAsync(staff, command, cancellationToken);
        if (error is not null)
            return error;

        db.Staff.Add(staff);
        await db.SaveChangesAsync(cancellationToken);
        await notifier.NotifySetupChangedAsync(staff.ShopId, cancellationToken);
        return (await LoadAsync(db.Staff.Where(s => s.Id == staff.Id), cancellationToken)).Single();
    }

    public async Task<Result<SettingsStaffDto>> UpdateAsync(int id, SaveStaffCommand command, CancellationToken cancellationToken = default)
    {
        var staff = await db.Staff
            .Include(s => s.Departments).Include(s => s.Services).Include(s => s.WorkingHours)
            .SingleOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (staff is null)
            return NotFound();

        var cleaned = command.Cleaned();
        if (IsCurrentUser(staff.UserId))
        {
            if (cleaned.Role != staff.Role)
                return SettingsChanges.FieldError("staff.invalid", "role", "You cannot change your own role.");
            if (!cleaned.IsActive)
                return SettingsChanges.FieldError("staff.invalid", "isActive", "You cannot deactivate yourself.");
        }

        var deactivating = staff.IsActive && !cleaned.IsActive;
        if (deactivating)
        {
            var now = clock.GetUtcNow().UtcDateTime;
            var waiting = await db.Appointments.CountAsync(
                a => a.StaffId == id && a.Status == AppointmentStatus.Booked && a.StartUtc >= now, cancellationToken);
            if (waiting > 0)
                return Error.Conflict("staff.has_future_appointments",
                    "Move or cancel this person's future bookings first.",
                    new Dictionary<string, object?> { ["count"] = waiting });
        }

        var roleChanged = cleaned.Role != staff.Role;
        var error = await ApplyAsync(staff, cleaned, cancellationToken);
        if (error is not null)
            return error;

        if (deactivating)
        {
            // Open set-password links die with the job.
            db.StaffInvitations.RemoveRange(await db.StaffInvitations
                .Where(i => i.StaffId == id && i.AcceptedUtc == null).ToListAsync(cancellationToken));
        }

        await db.SaveChangesAsync(cancellationToken);

        // The role is a claim inside the login cookie. Changing the security stamp makes the cookie fail its next
        // check (at most 5 minutes), so the person logs in again: with the new role, or not at all.
        if ((roleChanged || deactivating) && staff.UserId is { } userId)
            await logins.EndSessionsAsync(userId);

        await notifier.NotifySetupChangedAsync(staff.ShopId, cancellationToken);
        return (await LoadAsync(db.Staff.Where(s => s.Id == id), cancellationToken)).Single();
    }

    private async Task<Error?> ApplyAsync(Staff staff, SaveStaffCommand command, CancellationToken cancellationToken)
    {
        command = command.Cleaned();
        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
            return validation.ToError("staff.invalid");

        var departments = await db.Departments.Where(d => command.DepartmentIds.Contains(d.Id)).ToListAsync(cancellationToken);
        if (departments.Count != command.DepartmentIds.Count)
            return SettingsChanges.FieldError("staff.invalid", "departmentIds", "Unknown department.");

        var services = await db.Services.Where(s => command.ServiceIds.Contains(s.Id)).ToListAsync(cancellationToken);
        if (services.Count != command.ServiceIds.Count)
            return SettingsChanges.FieldError("staff.invalid", "serviceIds", "Unknown service.");
        if (services.Any(s => !command.DepartmentIds.Contains(s.DepartmentId)))
            return SettingsChanges.FieldError("staff.invalid", "serviceIds",
                "Services must belong to one of the person's departments.");

        staff.DisplayName = command.DisplayName!;
        staff.Role = command.Role;
        staff.Color = command.Color!;
        staff.IsActive = command.IsActive;

        Replace(staff.Departments, departments);
        Replace(staff.Services, services);

        // Shifts: keep the rows that did not change, so the audit trail only shows real changes.
        var wanted = command.WorkingHours.ToList();
        foreach (var shift in staff.WorkingHours.ToList())
        {
            var same = wanted.FirstOrDefault(w =>
                w.DayOfWeek == shift.DayOfWeek && w.StartTime == shift.StartTime && w.EndTime == shift.EndTime);
            if (same is null)
                db.WorkingHours.Remove(shift);
            else
                wanted.Remove(same);
        }
        foreach (var shift in wanted)
            staff.WorkingHours.Add(new WorkingHours { DayOfWeek = shift.DayOfWeek, StartTime = shift.StartTime, EndTime = shift.EndTime });

        return null;
    }

    private static void Replace<T>(ICollection<T> current, IReadOnlyCollection<T> wanted)
    {
        foreach (var gone in current.Where(x => !wanted.Contains(x)).ToList())
            current.Remove(gone);
        foreach (var added in wanted.Where(x => !current.Contains(x)).ToList())
            current.Add(added);
    }

    private async Task<List<SettingsStaffDto>> LoadAsync(IQueryable<Staff> query, CancellationToken cancellationToken)
    {
        var rows = await query.AsNoTracking()
            .Select(s => new
            {
                s.Id, s.DisplayName, s.Role, s.Color, s.IsActive, s.UserId,
                DepartmentIds = s.Departments.OrderBy(d => d.SortOrder).Select(d => d.Id).ToList(),
                ServiceIds = s.Services.OrderBy(x => x.Id).Select(x => x.Id).ToList(),
                WorkingHours = s.WorkingHours.OrderBy(w => w.DayOfWeek).ThenBy(w => w.StartTime)
                    .Select(w => new ShiftDto(w.DayOfWeek, w.StartTime, w.EndTime)).ToList()
            })
            .ToListAsync(cancellationToken);

        var now = clock.GetUtcNow().UtcDateTime;
        var staffIds = rows.Select(r => r.Id).ToList();
        var openLinks = await db.StaffInvitations.AsNoTracking()
            // Only the owner's links make someone "invited"; a reset link someone asked for is not shown here.
            .Where(i => staffIds.Contains(i.StaffId) && i.AcceptedUtc == null && i.ExpiresUtc > now
                && i.Purpose == StaffLinkPurpose.Invitation)
            .GroupBy(i => i.StaffId)
            .Select(g => new { StaffId = g.Key, ExpiresUtc = g.Max(i => i.ExpiresUtc) })
            .ToDictionaryAsync(x => x.StaffId, x => x.ExpiresUtc, cancellationToken);

        var userIds = rows.Where(r => r.UserId is not null).Select(r => r.UserId!.Value).ToList();
        var accounts = await logins.FindAsync(userIds, cancellationToken);

        return rows.Select(r =>
        {
            var account = r.UserId is { } uid ? accounts.GetValueOrDefault(uid) : null;
            DateTime? expires = openLinks.TryGetValue(r.Id, out var e) ? DateTime.SpecifyKind(e, DateTimeKind.Utc) : null;
            var status = account?.HasPassword == true ? LoginStatus.Active
                : expires is not null ? LoginStatus.Invited
                : LoginStatus.None;
            return new SettingsStaffDto(r.Id, r.DisplayName, r.Role, r.Color, r.IsActive, r.DepartmentIds, r.ServiceIds,
                r.WorkingHours, new StaffLoginDto(status, account?.Email, expires), IsCurrentUser(r.UserId));
        }).ToList();
    }

    private bool IsCurrentUser(int? userId) =>
        userId is not null && currentUser.UserId == userId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public static Error NotFound() => Error.NotFound("staff.not_found", "Staff member not found.");
}

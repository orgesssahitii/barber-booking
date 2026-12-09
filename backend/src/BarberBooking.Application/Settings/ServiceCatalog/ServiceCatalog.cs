using BarberBooking.Application.Common;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Settings.ServiceCatalog;

public sealed record SettingsDepartmentDto(int Id, string Name, string? NameEn, int SortOrder, bool IsActive);

public sealed record SettingsServiceDto(
    int Id,
    int DepartmentId,
    string Name,
    string? NameEn,
    string? Description,
    string? DescriptionEn,
    int DurationMinutes,
    int BufferAfterMinutes,
    decimal Price,
    bool ShowOnWebsite,
    bool IsActive,
    IReadOnlyList<int> StaffIds,
    bool HasAppointments);

public sealed record ServiceCatalogDto(IReadOnlyList<SettingsDepartmentDto> Departments, IReadOnlyList<SettingsServiceDto> Services);

/// <summary>A new service or the new state of an existing one (the whole form, not a patch).</summary>
public sealed record SaveServiceCommand(
    int DepartmentId,
    string? Name,
    string? NameEn,
    string? Description,
    string? DescriptionEn,
    int DurationMinutes,
    int BufferAfterMinutes,
    decimal Price,
    bool ShowOnWebsite,
    bool IsActive,
    IReadOnlyList<int> StaffIds)
{
    public SaveServiceCommand Cleaned() => this with
    {
        Name = SettingsChanges.Clean(Name),
        NameEn = SettingsChanges.Clean(NameEn),
        Description = SettingsChanges.Clean(Description),
        DescriptionEn = SettingsChanges.Clean(DescriptionEn),
        StaffIds = StaffIds.Distinct().ToList()
    };
}

/// <summary>
/// The rules that need no database. The dashboard checks the same rules before sending (settingsRules.ts);
/// this is the one that counts, because anyone can send any request.
/// </summary>
public sealed class SaveServiceCommandValidator : AbstractValidator<SaveServiceCommand>
{
    public const int MaxDurationMinutes = 480;
    public const int MaxBufferMinutes = 120;
    public const decimal MaxPrice = 10_000m;

    public SaveServiceCommandValidator()
    {
        // Lengths = the database columns (ServiceConfiguration).
        RuleFor(c => c.Name).NotEmpty().MaximumLength(150).OverridePropertyName("name");
        RuleFor(c => c.NameEn).MaximumLength(100).OverridePropertyName("nameEn");
        RuleFor(c => c.Description).MaximumLength(1000).OverridePropertyName("description");
        RuleFor(c => c.DescriptionEn).MaximumLength(500).OverridePropertyName("descriptionEn");

        // Multiples of 5 minutes: the calendar grid and every slot interval are made of 5-minute steps.
        RuleFor(c => c.DurationMinutes)
            .InclusiveBetween(5, MaxDurationMinutes)
            .Must(m => m % 5 == 0).WithMessage("Use steps of 5 minutes.")
            .OverridePropertyName("durationMinutes");
        RuleFor(c => c.BufferAfterMinutes)
            .InclusiveBetween(0, MaxBufferMinutes)
            .Must(m => m % 5 == 0).WithMessage("Use steps of 5 minutes.")
            .OverridePropertyName("bufferAfterMinutes");

        RuleFor(c => c.Price)
            .InclusiveBetween(0m, MaxPrice)
            .Must(p => decimal.Round(p, 2) == p).WithMessage("At most two decimals (cents).")
            .OverridePropertyName("price");
    }
}

/// <summary>
/// Services in the owner's settings: list, add, change, delete. A service that was ever booked is never deleted
/// (the appointments keep pointing at it); the owner hides it instead (IsActive = false, ShowOnWebsite = false).
/// Changing a duration or price does not touch existing bookings: they keep their own times and PriceAtBooking.
/// </summary>
public sealed class ServiceCatalogHandler(
    IApplicationDbContext db,
    ICurrentShop currentShop,
    IValidator<SaveServiceCommand> validator,
    ICalendarNotifier notifier)
{
    public async Task<ServiceCatalogDto> ListAsync(CancellationToken cancellationToken = default)
    {
        var departments = await db.Departments.AsNoTracking()
            .OrderBy(d => d.SortOrder).ThenBy(d => d.Id)
            .Select(d => new SettingsDepartmentDto(d.Id, d.Name, d.NameEn, d.SortOrder, d.IsActive))
            .ToListAsync(cancellationToken);

        var services = await Project(db.Services.OrderBy(s => s.Department.SortOrder).ThenBy(s => s.Id))
            .ToListAsync(cancellationToken);

        return new ServiceCatalogDto(departments, services);
    }

    public async Task<Result<SettingsServiceDto>> CreateAsync(SaveServiceCommand command, CancellationToken cancellationToken = default)
    {
        var service = new Domain.Entities.Service();
        var result = await ApplyAsync(service, command, cancellationToken);
        if (result is not null)
            return result;

        db.Services.Add(service);
        await db.SaveChangesAsync(cancellationToken);
        await notifier.NotifySetupChangedAsync(currentShop.RequiredShopId(), cancellationToken);
        return await GetAsync(service.Id, cancellationToken);
    }

    public async Task<Result<SettingsServiceDto>> UpdateAsync(int id, SaveServiceCommand command, CancellationToken cancellationToken = default)
    {
        // The tenant filter (via the department) makes another shop's service look like it does not exist.
        var service = await db.Services.Include(s => s.Staff).SingleOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (service is null)
            return NotFound();

        var result = await ApplyAsync(service, command, cancellationToken);
        if (result is not null)
            return result;

        await db.SaveChangesAsync(cancellationToken);
        await notifier.NotifySetupChangedAsync(currentShop.RequiredShopId(), cancellationToken);
        return await GetAsync(service.Id, cancellationToken);
    }

    public async Task<Result<bool>> DeleteAsync(int id, CancellationToken cancellationToken = default)
    {
        var service = await db.Services.Include(s => s.Staff).SingleOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (service is null)
            return NotFound();

        if (await db.Appointments.AnyAsync(a => a.ServiceId == id, cancellationToken))
            return Error.Conflict("service.in_use",
                "This service has bookings, so it stays in the history. Hide it instead (not active, not on the website).");

        // The staff links are join rows EF removes itself (ClientCascade), so they were loaded above.
        db.Services.Remove(service);
        await db.SaveChangesAsync(cancellationToken);
        await notifier.NotifySetupChangedAsync(currentShop.RequiredShopId(), cancellationToken);
        return true;
    }

    /// <summary>Validates and copies the form onto the entity. Returns the error, or null when all is well.</summary>
    private async Task<Error?> ApplyAsync(Domain.Entities.Service service, SaveServiceCommand command, CancellationToken cancellationToken)
    {
        command = command.Cleaned();
        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
            return validation.ToError("service.invalid");

        // Rules that need the database. Ids from the request are only trusted after they were found in this shop.
        if (!await db.Departments.AnyAsync(d => d.Id == command.DepartmentId, cancellationToken))
            return SettingsChanges.FieldError("service.invalid", "departmentId", "Choose a department.");

        var staff = await db.Staff
            .Where(s => command.StaffIds.Contains(s.Id))
            .Select(s => new { Staff = s, InDepartment = s.Departments.Any(d => d.Id == command.DepartmentId) })
            .ToListAsync(cancellationToken);
        if (staff.Count != command.StaffIds.Count)
            return SettingsChanges.FieldError("service.invalid", "staffIds", "Unknown staff member.");
        if (staff.Any(s => !s.InDepartment))
            return SettingsChanges.FieldError("service.invalid", "staffIds",
                "Only staff of the service's department can offer it.");

        service.DepartmentId = command.DepartmentId;
        service.Name = command.Name!;
        service.NameEn = command.NameEn;
        service.Description = command.Description;
        service.DescriptionEn = command.DescriptionEn;
        service.DurationMinutes = command.DurationMinutes;
        service.BufferAfterMinutes = command.BufferAfterMinutes;
        service.Price = command.Price;
        service.ShowOnWebsite = command.ShowOnWebsite;
        service.IsActive = command.IsActive;

        // Replace the links: EF works out which join rows to insert and which to delete.
        var wanted = staff.Select(s => s.Staff).ToList();
        foreach (var gone in service.Staff.Where(s => !wanted.Contains(s)).ToList())
            service.Staff.Remove(gone);
        foreach (var added in wanted.Where(s => !service.Staff.Contains(s)))
            service.Staff.Add(added);

        return null;
    }

    private Task<SettingsServiceDto> GetAsync(int id, CancellationToken cancellationToken) =>
        Project(db.Services.Where(s => s.Id == id)).SingleAsync(cancellationToken);

    private IQueryable<SettingsServiceDto> Project(IQueryable<Domain.Entities.Service> services) =>
        services.AsNoTracking().Select(s => new SettingsServiceDto(
            s.Id, s.DepartmentId, s.Name, s.NameEn, s.Description, s.DescriptionEn,
            s.DurationMinutes, s.BufferAfterMinutes, s.Price, s.ShowOnWebsite, s.IsActive,
            s.Staff.OrderBy(x => x.Id).Select(x => x.Id).ToList(),
            db.Appointments.Any(a => a.ServiceId == s.Id)));

    public static Error NotFound() => Error.NotFound("service.not_found", "Service not found.");
}

using BarberBooking.Application.Booking.Common;
using BarberBooking.Application.Booking.GetAvailableSlots;
using BarberBooking.Application.Common;
using BarberBooking.Application.Emails;
using BarberBooking.Domain.Customers;
using BarberBooking.Domain.Entities;
using BarberBooking.Domain.Enums;
using BarberBooking.Domain.Scheduling;
using FluentValidation;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Application.Booking.CreateAppointment;

/// <summary>
/// Books an appointment without ever double-booking:
/// 1. Validate and resolve shop, service and candidate staff (no locks yet).
/// 2. Open a transaction and take exclusive application locks on "staff:{id}:{date}" for every candidate
///    (ascending Id) plus "customer:{shop}:{phone}". Any other booking for those staff members on that day
///    now waits here until we commit.
/// 3. Re-run the SlotCalculator with fresh data inside the lock; the requested start must be one of the slots.
/// 4. Find or create the customer, insert the appointment and its confirmation email, commit (which releases the locks).
/// If the start is no longer free, roll back and return 409 with the day's current free slots.
/// </summary>
public sealed class CreateAppointmentHandler(
    IApplicationDbContext db,
    BookingSchedule schedule,
    IScheduleLock scheduleLock,
    IValidator<CreateAppointmentCommand> validator,
    GetAvailableSlotsHandler slotsHandler,
    ICalendarNotifier notifier,
    AppointmentEmails emails,
    OwnerNotifications ownerNotifications,
    TimeProvider clock)
{
    public async Task<Result<AppointmentConfirmation>> HandleAsync(
        CreateAppointmentCommand command, CancellationToken cancellationToken = default)
    {
        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
            return validation.ToError("booking.invalid_request");

        var shop = await schedule.FindShopAsync(command.ShopSlug, cancellationToken);
        if (shop is null)
            return Error.NotFound("shop.not_found", $"Shop '{command.ShopSlug}' was not found.");

        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var timeCheck = BookingSchedule.CheckStartTime(
            command.StartLocal, command.StartOffset, shop, nowUtc, nameof(command.StartLocal), out var startUtc);
        if (timeCheck is not null)
            return timeCheck;
        var localDate = DateOnly.FromDateTime(command.StartLocal);

        var service = await schedule.FindServiceAsync(shop.Id, command.ServiceId, cancellationToken);
        if (service is null)
            return Error.NotFound("service.not_found", $"Service {command.ServiceId} was not found.");

        var candidates = await schedule.FindStaffForServiceAsync(shop.Id, service.Id, command.StaffId, cancellationToken);
        if (candidates.Count == 0)
        {
            return command.StaffId is null
                ? Error.Conflict("booking.no_staff", "Nobody offers this service at the moment.")
                : Error.NotFound("staff.not_found", $"Staff member {command.StaffId} was not found or does not offer this service.");
        }

        PhoneNumbers.TryNormalize(command.CustomerPhone, out var phone);   // valid: checked by the validator

        // --- Critical section: everything below runs under the locks, in one transaction ---
        await using var scope = await scheduleLock.AcquireAsync(
            ScheduleLockKeys.ForBooking(candidates.Select(c => c.Id), localDate, shop.Id, phone), cancellationToken);
        if (scope is null)
            return Error.Conflict("booking.busy", "The schedule is busy right now. Please try again.");

        var schedules = await schedule.ComputeAsync(
            shop, service, candidates.Select(c => c.Id).ToList(), localDate, nowUtc, null, cancellationToken);

        // "Anyone available": among those free at that start, take the one with the fewest appointments that
        // day (spreads the work and keeps busy people's remaining gaps open); ties go to the lowest Id.
        var chosen = candidates
            .Where(c => schedules[c.Id].Slots.Any(s => s.StartUtc == startUtc))
            .OrderBy(c => schedules[c.Id].AppointmentCount)
            .ThenBy(c => c.Id)
            .FirstOrDefault();

        if (chosen is null)
            return await SlotTakenAsync(command.ShopSlug, service.Id, command.StaffId, localDate, cancellationToken);

        var customer = await db.Customers.SingleOrDefaultAsync(c => c.ShopId == shop.Id && c.Phone == phone, cancellationToken);
        var email = string.IsNullOrWhiteSpace(command.CustomerEmail) ? null : command.CustomerEmail.Trim();
        if (customer is null)
        {
            customer = new Customer { ShopId = shop.Id, Name = command.CustomerName.Trim(), Phone = phone, Email = email };
            db.Customers.Add(customer);
        }
        else if (customer.Email is null && email is not null)
        {
            customer.Email = email;   // keep the name staff know them by; only fill in what is missing
        }

        // The language of their latest online booking: reminders and changes made by staff use it later.
        customer.PreferredLanguage = command.Language;

        var appointment = new Appointment
        {
            ShopId = shop.Id,
            StaffId = chosen.Id,
            Customer = customer,
            ServiceId = service.Id,
            StartUtc = startUtc,
            EndUtc = startUtc.AddMinutes(service.DurationMinutes),
            Status = AppointmentStatus.Booked,
            Source = BookingSource.Online,
            PriceAtBooking = service.Price,
            Notes = string.IsNullOrWhiteSpace(command.Notes) ? null : command.Notes.Trim(),
            ManageToken = ManageTokens.Create(),
            CreatedUtc = nowUtc
        };
        db.Appointments.Add(appointment);

        await db.SaveChangesAsync(cancellationToken);
        // The confirmation and the owners' notices need the new Id; still inside the transaction, so they
        // commit with the booking.
        var confirmation = await emails.QueueConfirmationAsync(appointment, cancellationToken);
        var ownerNotices = await ownerNotifications.QueueNewOnlineBookingAsync(appointment, cancellationToken);
        if (confirmation || ownerNotices > 0)
            await db.SaveChangesAsync(cancellationToken);
        await scope.CommitAsync(cancellationToken);

        // Open dashboards show the new online booking right away.
        await notifier.NotifyAsync(new CalendarChange(shop.Id, CalendarChangeKinds.AppointmentCreated,
            [chosen.Id], [localDate], appointment.Id, BookingSource.Online), cancellationToken);

        return new AppointmentConfirmation(
            appointment.Id,
            service.Id,
            service.Name,
            service.NameEn,
            chosen.Id,
            chosen.DisplayName,
            ShopTime.ToLocal(appointment.StartUtc, shop.TimeZone),
            ShopTime.ToLocal(appointment.EndUtc, shop.TimeZone),
            appointment.PriceAtBooking,
            appointment.ManageToken);
    }

    private async Task<Error> SlotTakenAsync(
        string slug, int serviceId, int? staffId, DateOnly localDate, CancellationToken cancellationToken)
    {
        var fresh = await slotsHandler.HandleAsync(new GetAvailableSlotsQuery(slug, serviceId, staffId, localDate), cancellationToken);
        return Error.Conflict(
            "booking.slot_taken",
            "This time is no longer available. Please choose another one.",
            new Dictionary<string, object?> { ["availableSlots"] = fresh.IsSuccess ? fresh.Value : null });
    }
}

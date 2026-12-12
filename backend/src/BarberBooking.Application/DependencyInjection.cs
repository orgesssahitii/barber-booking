using BarberBooking.Application.Calendar.GetCalendarSetup;
using BarberBooking.Application.Booking.Common;
using BarberBooking.Application.Common;
using BarberBooking.Application.Booking.CreateAppointment;
using BarberBooking.Application.Booking.GetAvailableSlots;
using BarberBooking.Application.Booking.ManageAppointment;
using BarberBooking.Application.Gallery.GetPublishedGallery;
using BarberBooking.Application.Gallery.Manage;
using BarberBooking.Application.Calendar.Common;
using BarberBooking.Application.Calendar.GetCalendar;
using BarberBooking.Application.Calendar.QuickAdd;
using BarberBooking.Application.Calendar.TimeOff;
using BarberBooking.Application.Calendar.UpdateAppointment;
using BarberBooking.Application.Customers.SearchCustomers;
using BarberBooking.Application.Emails;
using BarberBooking.Application.Settings.GetShopSettings;
using BarberBooking.Application.Settings.Invitations;
using BarberBooking.Application.Media;
using BarberBooking.Application.Settings.Profile;
using BarberBooking.Application.Settings.ServiceCatalog;
using BarberBooking.Application.Settings.Team;
using BarberBooking.Application.Settings.UpdateShopSettings;
using BarberBooking.Application.Shops.GetPublicShop;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace BarberBooking.Application;

public static class DependencyInjection
{
    /// <summary>Registers the use-case handlers and validators.</summary>
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssembly(typeof(DependencyInjection).Assembly);

        // The clock. Handlers ask TimeProvider for "now", so tests can substitute a fixed time.
        services.TryAddSingleton(TimeProvider.System);

        services.AddScoped<ShopResolver>();
        services.AddScoped<BookingSchedule>();
        services.AddScoped<GetAvailableSlotsHandler>();
        services.AddScoped<CreateAppointmentHandler>();
        services.AddScoped<ManagedAppointments>();
        services.AddScoped<GetAppointmentByTokenHandler>();
        services.AddScoped<CancelAppointmentHandler>();
        services.AddScoped<RescheduleAppointmentHandler>();
        services.AddScoped<GetPublicShopHandler>();
        services.AddScoped<GetPublishedGalleryHandler>();
        services.AddScoped<GetShopSettingsHandler>();
        services.AddScoped<UpdateShopSettingsHandler>();
        services.AddScoped<ShopProfileHandler>();
        services.AddScoped<MediaUrls>();
        services.AddScoped<ImageUploads>();
        services.AddScoped<ShopBranding>();
        services.AddScoped<GalleryHandler>();
        services.AddScoped<ShopImagesHandler>();
        services.AddScoped<UnusedImageCleanup>();
        services.AddScoped<ServiceCatalogHandler>();
        services.AddScoped<TeamHandler>();
        services.AddScoped<StaffInvitationsHandler>();
        services.AddScoped<PasswordResetHandler>();
        services.AddScoped<StaffAppointments>();
        services.AddScoped<StaffBookingRules>();
        services.AddScoped<GetCalendarHandler>();
        services.AddScoped<GetCalendarSetupHandler>();
        services.AddScoped<QuickAddAppointmentHandler>();
        services.AddScoped<UpdateStaffAppointmentHandler>();
        services.AddScoped<TimeOffHandlers>();
        services.AddScoped<SearchCustomersHandler>();
        services.AddScoped<AppointmentEmails>();
        services.AddScoped<OwnerNotifications>();
        services.AddScoped<QueueRemindersHandler>();

        return services;
    }
}

using BarberBooking.Application.Booking.Common;
using BarberBooking.Application.Common;
using BarberBooking.Application.Booking.CreateAppointment;
using BarberBooking.Application.Booking.GetAvailableSlots;
using BarberBooking.Application.Booking.ManageAppointment;
using BarberBooking.Application.Gallery.GetPublishedGallery;
using BarberBooking.Application.Calendar.GetStaffAppointment;
using BarberBooking.Application.Settings.GetShopSettings;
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
        services.AddScoped<GetStaffAppointmentHandler>();

        return services;
    }
}

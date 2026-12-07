using BarberBooking.Application.Booking.GetAvailableSlots;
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

        services.AddScoped<GetAvailableSlotsHandler>();
        services.AddScoped<GetPublicShopHandler>();

        return services;
    }
}

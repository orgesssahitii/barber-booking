using FluentValidation;

namespace BarberBooking.Application.Booking.GetAvailableSlots;

/// <summary>
/// Checks that need no database. Rules that depend on the shop (unknown slug, the shop's own
/// "today" for the 28-day limit) are checked in the handler.
/// </summary>
public sealed class GetAvailableSlotsQueryValidator : AbstractValidator<GetAvailableSlotsQuery>
{
    public GetAvailableSlotsQueryValidator()
    {
        RuleFor(q => q.ShopSlug).NotEmpty().MaximumLength(100);
        RuleFor(q => q.ServiceId).GreaterThan(0);
        RuleFor(q => q.StaffId).GreaterThan(0).When(q => q.StaffId is not null);
        RuleFor(q => q.LocalDate).NotEqual(default(DateOnly)).WithMessage("A date is required.");
        RuleFor(q => q.ManageToken).MaximumLength(64);
    }
}

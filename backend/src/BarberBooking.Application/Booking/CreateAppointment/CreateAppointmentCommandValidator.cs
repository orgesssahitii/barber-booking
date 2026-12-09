using BarberBooking.Application.Common;
using BarberBooking.Domain.Customers;
using FluentValidation;

namespace BarberBooking.Application.Booking.CreateAppointment;

/// <summary>
/// Input rules that need no database. "In the future" and "within 28 days" depend on the shop's time zone
/// and are checked in the handler.
/// </summary>
public sealed class CreateAppointmentCommandValidator : AbstractValidator<CreateAppointmentCommand>
{
    public CreateAppointmentCommandValidator()
    {
        RuleFor(c => c.ShopSlug).NotEmpty().MaximumLength(100);
        RuleFor(c => c.ServiceId).GreaterThan(0);
        RuleFor(c => c.StaffId).GreaterThan(0).When(c => c.StaffId is not null);
        RuleFor(c => c.StartLocal).NotEqual(default(DateTime)).WithMessage("A start time is required.");

        RuleFor(c => c.CustomerName)
            .Must(name => !string.IsNullOrWhiteSpace(name)).WithMessage("Please enter your name.")
            .MaximumLength(150);

        RuleFor(c => c.CustomerPhone)
            .Must(phone => !string.IsNullOrWhiteSpace(phone)).WithMessage("Please enter your phone number.")
            // Only the format check waits for a non-empty value. Without CurrentValidator, When() would also
            // switch off the "required" rule above (it applies to every rule before it in the chain).
            .Must(phone => PhoneNumbers.TryNormalize(phone, out _))
                .When(c => !string.IsNullOrWhiteSpace(c.CustomerPhone), ApplyConditionTo.CurrentValidator)
                .WithMessage("Please enter a valid phone number, e.g. 044 123 456 or +383 44 123 456.");

        RuleFor(c => c.CustomerEmail)
            .EmailAddress().MaximumLength(256)
            .When(c => !string.IsNullOrWhiteSpace(c.CustomerEmail));

        RuleFor(c => c.Notes).MaximumLength(500);

        RuleFor(c => c.Language)
            .Must(language => language is Bilingual.Albanian or Bilingual.English)
            .WithMessage("Language must be 'sq' or 'en'.");
    }
}

using FluentValidation.Results;

namespace BarberBooking.Application.Common;

public static class ValidationExtensions
{
    /// <summary>FluentValidation failures as an <see cref="Error"/> with errors grouped per field.</summary>
    public static Error ToError(this ValidationResult validation, string code) =>
        Error.Validation(code, "The request is not valid.",
            validation.Errors
                .GroupBy(e => e.PropertyName)
                .ToDictionary(g => g.Key, g => g.Select(e => e.ErrorMessage).ToArray()));
}

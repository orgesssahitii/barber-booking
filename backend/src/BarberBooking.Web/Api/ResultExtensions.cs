using BarberBooking.Application.Common;

namespace BarberBooking.Web.Api;

/// <summary>Turns an Application <see cref="Error"/> into an RFC 9457 ProblemDetails response.</summary>
public static class ResultExtensions
{
    public static IResult ToProblem(this Error error)
    {
        var extensions = new Dictionary<string, object?> { ["code"] = error.Code };
        foreach (var (key, value) in error.Extensions ?? new Dictionary<string, object?>())
            extensions[key] = value;

        return error.Type switch
        {
            ErrorType.Validation => TypedResults.ValidationProblem(
                error.FieldErrors ?? new Dictionary<string, string[]> { [""] = [error.Message] },
                detail: error.Message,
                extensions: extensions),
            ErrorType.NotFound => TypedResults.Problem(
                statusCode: StatusCodes.Status404NotFound, title: "Not found", detail: error.Message, extensions: extensions),
            ErrorType.Conflict => TypedResults.Problem(
                statusCode: StatusCodes.Status409Conflict, title: "Conflict", detail: error.Message, extensions: extensions),
            _ => TypedResults.Problem(statusCode: StatusCodes.Status500InternalServerError, detail: error.Message)
        };
    }
}

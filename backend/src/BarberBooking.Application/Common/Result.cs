namespace BarberBooking.Application.Common;

public enum ErrorType
{
    Validation,
    NotFound,
    Conflict
}

/// <summary>
/// An expected failure of a use case. The Web layer turns it into the matching HTTP status
/// (400 / 404 / 409) with ProblemDetails. FieldErrors is filled for validation failures.
/// Extensions carries extra data for the client (e.g. fresh available slots with a 409).
/// </summary>
public sealed record Error(
    ErrorType Type,
    string Code,
    string Message,
    IReadOnlyDictionary<string, string[]>? FieldErrors = null,
    IReadOnlyDictionary<string, object?>? Extensions = null)
{
    public static Error NotFound(string code, string message) => new(ErrorType.NotFound, code, message);

    public static Error Conflict(string code, string message, IReadOnlyDictionary<string, object?>? extensions = null) =>
        new(ErrorType.Conflict, code, message, Extensions: extensions);

    public static Error Validation(string code, string message, IReadOnlyDictionary<string, string[]>? fieldErrors = null) =>
        new(ErrorType.Validation, code, message, fieldErrors);
}

/// <summary>Either a value or an <see cref="Error"/>. Used instead of exceptions for expected outcomes.</summary>
public sealed class Result<T>
{
    private readonly T? _value;

    private Result(T value) { _value = value; IsSuccess = true; }
    private Result(Error error) { Error = error; }

    public bool IsSuccess { get; }
    public Error? Error { get; }

    public T Value => IsSuccess
        ? _value!
        : throw new InvalidOperationException("A failed result has no value.");

    public static implicit operator Result<T>(T value) => new(value);
    public static implicit operator Result<T>(Error error) => new(error);
}

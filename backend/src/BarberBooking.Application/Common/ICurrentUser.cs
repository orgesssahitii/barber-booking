namespace BarberBooking.Application.Common;

/// <summary>
/// The user behind the current request. Null when nobody is logged in (public website, booking links,
/// background jobs). Used for audit fields; connected to ASP.NET Core Identity in Phase 3.
/// </summary>
public interface ICurrentUser
{
    string? UserId { get; }
}

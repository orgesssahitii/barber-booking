namespace BarberBooking.Application.Common;

/// <summary>What the settings screens need to know about a staff member's login. Language: dashboard language or null.</summary>
public sealed record StaffLoginInfo(int UserId, string? Email, bool HasPassword, string? Language = null);

/// <summary>
/// The staff logins (ASP.NET Core Identity users). Implemented in Infrastructure, so the use cases never see
/// Identity's classes, password hashes or token providers.
/// </summary>
public interface IStaffLogins
{
    /// <summary>The login with this email (user name), or null.</summary>
    Task<int?> FindByEmailAsync(string email);

    Task<IReadOnlyDictionary<int, StaffLoginInfo>> FindAsync(IReadOnlyCollection<int> userIds, CancellationToken cancellationToken);

    /// <summary>
    /// Makes sure the staff member has a login with this email: creates one without a password (it cannot be used
    /// to sign in yet), or changes the email of the existing one. Fails with 409 staff.email_taken when another
    /// login already uses the email. Returns the user id.
    /// </summary>
    Task<Result<int>> EnsureLoginAsync(int? userId, string email, CancellationToken cancellationToken);

    /// <summary>Password rules (length etc.) without saving anything. Empty = fine.</summary>
    Task<IReadOnlyList<string>> CheckPasswordAsync(int userId, string password);

    /// <summary>Sets (or replaces) the password, marks the email as confirmed and ends every other session of the user.</summary>
    Task<Result<bool>> SetPasswordAsync(int userId, string password);

    /// <summary>
    /// Ends the user's sessions: the security stamp changes, so their cookie fails its next check (within 5 minutes)
    /// and they log in again with fresh claims (new role) or not at all (deactivated).
    /// </summary>
    Task EndSessionsAsync(int userId);
}

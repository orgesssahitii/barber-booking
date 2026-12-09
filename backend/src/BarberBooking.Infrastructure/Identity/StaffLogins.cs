using BarberBooking.Application.Common;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Infrastructure.Identity;

/// <summary><see cref="IStaffLogins"/> on top of ASP.NET Core Identity's UserManager (same DbContext as the rest).</summary>
public sealed class StaffLogins(UserManager<AppUser> users) : IStaffLogins
{
    public async Task<int?> FindByEmailAsync(string email) => (await users.FindByEmailAsync(email))?.Id;

    public async Task<IReadOnlyDictionary<int, StaffLoginInfo>> FindAsync(IReadOnlyCollection<int> userIds, CancellationToken cancellationToken)
    {
        if (userIds.Count == 0)
            return new Dictionary<int, StaffLoginInfo>();

        return await users.Users.AsNoTracking()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new StaffLoginInfo(u.Id, u.Email, u.PasswordHash != null, u.PreferredLanguage))
            .ToDictionaryAsync(u => u.UserId, cancellationToken);
    }

    public async Task<Result<int>> EnsureLoginAsync(int? userId, string email, CancellationToken cancellationToken)
    {
        // Emails are unique across all logins (every shop): one person, one login.
        var owner = await users.FindByEmailAsync(email);
        if (owner is not null && owner.Id != userId)
            return Error.Conflict("staff.email_taken", "Another login already uses this email.");

        var user = userId is null ? null : await users.FindByIdAsync(userId.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (user is null)
        {
            // No password: this login cannot be used until the link sets one.
            user = new AppUser { UserName = email, Email = email };
            return Check(await users.CreateAsync(user)) ?? (Result<int>)user.Id;
        }

        if (!string.Equals(user.Email, email, StringComparison.OrdinalIgnoreCase))
        {
            // The login name is the email (see the login page), so both change together.
            var failed = Check(await users.SetEmailAsync(user, email)) ?? Check(await users.SetUserNameAsync(user, email));
            if (failed is not null)
                return failed;
        }
        return user.Id;
    }

    public async Task<IReadOnlyList<string>> CheckPasswordAsync(int userId, string password)
    {
        var user = await FindAsync(userId);
        var problems = new List<string>();
        foreach (var validator in users.PasswordValidators)
        {
            var result = await validator.ValidateAsync(users, user, password);
            problems.AddRange(result.Errors.Select(e => e.Description));
        }
        return problems;
    }

    public async Task<Result<bool>> SetPasswordAsync(int userId, string password)
    {
        var user = await FindAsync(userId);
        if (await users.HasPasswordAsync(user))
        {
            var removed = Check(await users.RemovePasswordAsync(user));
            if (removed is not null)
                return removed;
        }

        // AddPassword also changes the security stamp: sessions logged in with the old password end.
        var added = Check(await users.AddPasswordAsync(user, password));
        if (added is not null)
            return added;

        // The link reached the person, which proves the email. Clear a lockout from earlier failed attempts.
        user.EmailConfirmed = true;
        await users.UpdateAsync(user);
        await users.SetLockoutEndDateAsync(user, null);
        await users.ResetAccessFailedCountAsync(user);
        return true;
    }

    public async Task EndSessionsAsync(int userId) =>
        await users.UpdateSecurityStampAsync(await FindAsync(userId));

    private async Task<AppUser> FindAsync(int userId) =>
        await users.FindByIdAsync(userId.ToString(System.Globalization.CultureInfo.InvariantCulture))
        ?? throw new InvalidOperationException($"Login {userId} does not exist.");

    private static Error? Check(IdentityResult result) =>
        result.Succeeded
            ? null
            : result.Errors.Any(e => e.Code is "DuplicateEmail" or "DuplicateUserName")
                ? Error.Conflict("staff.email_taken", "Another login already uses this email.")
                : Error.Validation("login.invalid", string.Join(" ", result.Errors.Select(e => e.Description)),
                    new Dictionary<string, string[]> { ["email"] = result.Errors.Select(e => e.Description).ToArray() });
}

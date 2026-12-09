using Microsoft.AspNetCore.DataProtection;

namespace BarberBooking.Infrastructure.Email;

/// <summary>
/// Encrypts the one secret an outbox email may carry (manage token, set-password token) with ASP.NET Core
/// Data Protection, the same key ring that protects the login cookies. A copy of the database alone (a
/// backup, a support query) then contains no working link. The key ring must be kept in production
/// (persisted keys), which the login cookies already require.
/// </summary>
public sealed class EmailSecretProtector(IDataProtectionProvider provider)
{
    private readonly IDataProtector _protector = provider.CreateProtector("BarberBooking.EmailOutbox.Secret.v1");

    public string Protect(string secret) => _protector.Protect(secret);

    public string Unprotect(string protectedSecret) => _protector.Unprotect(protectedSecret);
}

using Microsoft.AspNetCore.Identity;

namespace BarberBooking.Infrastructure.Identity;

/// <summary>
/// A login (ASP.NET Core Identity user, table AspNetUsers). Int keys like the rest of the model.
/// Who the person is in the shop (name, role, shop) lives on <c>Staff</c>, linked by <c>Staff.UserId</c>;
/// this class only holds what the login itself needs.
/// </summary>
public class AppUser : IdentityUser<int>
{
    /// <summary>Dashboard language chosen by the user ("sq" or "en"); null = shop default.</summary>
    public string? PreferredLanguage { get; set; }
}

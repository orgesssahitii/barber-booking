namespace BarberBooking.Domain.Entities;

/// <summary>
/// A one-time link the owner gives a staff member to set their password (first login, or a forgotten password).
/// Only a hash of the secret is stored: whoever reads the database (or a backup) still cannot use a link.
/// </summary>
public class StaffInvitation
{
    public int Id { get; set; }
    public int ShopId { get; set; }
    public int StaffId { get; set; }

    /// <summary>SHA-256 of the secret in the link (32 bytes).</summary>
    public byte[] TokenHash { get; set; } = [];

    public DateTime CreatedUtc { get; set; }
    public DateTime ExpiresUtc { get; set; }

    /// <summary>Set when the link was used; a used link never works again.</summary>
    public DateTime? AcceptedUtc { get; set; }

    /// <summary>The login (Identity user id) of the owner who created the link.</summary>
    public string? CreatedBy { get; set; }

    public Staff Staff { get; set; } = null!;
}

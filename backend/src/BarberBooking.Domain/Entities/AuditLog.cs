using BarberBooking.Domain.Enums;

namespace BarberBooking.Domain.Entities;

/// <summary>
/// One change to an audited entity (who, when, what). Written automatically when the database is saved;
/// never edited. Values are JSON objects of property name -> value: for an update only the changed
/// properties, for an insert only NewValues, for a delete only OldValues.
/// </summary>
public class AuditLog
{
    public long Id { get; set; }
    public int ShopId { get; set; }
    public string EntityName { get; set; } = string.Empty;
    public string EntityId { get; set; } = string.Empty;
    public AuditAction Action { get; set; }

    /// <summary>The logged-in user; null for public (customer) actions and system jobs.</summary>
    public string? UserId { get; set; }

    public DateTime TimestampUtc { get; set; }
    public string? OldValues { get; set; }
    public string? NewValues { get; set; }
}

using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using BarberBooking.Application.Common;
using BarberBooking.Domain.Entities;
using BarberBooking.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Storage;

namespace BarberBooking.Infrastructure.Persistence.Auditing;

/// <summary>
/// Writes an <see cref="AuditLog"/> row for every insert, update and delete of the audited entities, and
/// stamps Appointment.CreatedBy / UpdatedBy / UpdatedUtc. Works in two steps because new rows only get
/// their Id from the database: changes are collected before the save (old values are still known then),
/// the audit rows are written right after it. Both saves run in one transaction (the caller's, or one
/// opened here), so a change is never stored without its audit row.
/// One instance per DbContext (scoped), so the per-save state below is not shared.
/// </summary>
public sealed class AuditSaveChangesInterceptor(ICurrentUser currentUser, TimeProvider clock) : SaveChangesInterceptor
{
    private static readonly HashSet<Type> AuditedTypes =
    [
        typeof(Shop), typeof(Appointment), typeof(Customer), typeof(Service), typeof(Staff),
        typeof(OpeningHours), typeof(WorkingHours), typeof(TimeOff), typeof(StaffInvitation), typeof(UploadedImage),
        typeof(GalleryImage)
    ];

    // The many-to-many join tables (no class of their own): who offers which service, who works in which department.
    private static readonly HashSet<string> AuditedJoinTables = ["StaffDepartments", "StaffServices"];

    // Secrets, concurrency tokens and the audit stamps themselves (already in the AuditLog row).
    private static readonly HashSet<string> NotRecorded =
    [
        nameof(Appointment.RowVersion), nameof(Appointment.ManageToken),
        nameof(Appointment.CreatedBy), nameof(Appointment.UpdatedBy), nameof(Appointment.UpdatedUtc),
        nameof(StaffInvitation.TokenHash)
    ];

    private static readonly JsonSerializerOptions Json = new()
    {
        Converters = { new JsonStringEnumConverter() },
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping   // ë stays ë in the stored JSON (never rendered as HTML)
    };

    private sealed record PendingAudit(
        EntityEntry Entry,
        AuditAction Action,
        Dictionary<string, object?>? OldValues,
        Dictionary<string, object?>? NewValues,
        Dictionary<string, object?>? Snapshot);

    private List<PendingAudit>? _pending;
    private IDbContextTransaction? _ownTransaction;
    private bool _writingAudit;

    // ---------- before the save ----------

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        if (eventData.Context is { } context && !_writingAudit && Prepare(context))
            _ownTransaction = context.Database.BeginTransaction();
        return result;
    }

    public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } context && !_writingAudit && Prepare(context))
            _ownTransaction = await context.Database.BeginTransactionAsync(cancellationToken);
        return result;
    }

    /// <summary>Stamps appointments and collects the changes. True when a transaction must be opened here.</summary>
    private bool Prepare(DbContext context)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        foreach (var entry in context.ChangeTracker.Entries<Appointment>())
        {
            if (entry.State == EntityState.Added)
                entry.Entity.CreatedBy = currentUser.UserId;
            else if (entry.State == EntityState.Modified)
            {
                entry.Entity.UpdatedBy = currentUser.UserId;
                entry.Entity.UpdatedUtc = now;
            }
        }

        _pending = [];
        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (!IsAudited(entry))
                continue;

            switch (entry.State)
            {
                case EntityState.Added:
                    // Values (and the Id) are read after the save, when generated keys and FKs are final.
                    _pending.Add(new PendingAudit(entry, AuditAction.Added, null, null, null));
                    break;

                case EntityState.Modified:
                    var changed = entry.Properties
                        .Where(p => p.IsModified && !NotRecorded.Contains(p.Metadata.Name)
                                    && !Equals(p.OriginalValue, p.CurrentValue))
                        .ToList();
                    if (changed.Count > 0)
                    {
                        _pending.Add(new PendingAudit(entry, AuditAction.Modified,
                            changed.ToDictionary(p => p.Metadata.Name, p => p.OriginalValue),
                            changed.ToDictionary(p => p.Metadata.Name, p => p.CurrentValue),
                            Values(entry, original: false)));
                    }
                    break;

                case EntityState.Deleted:
                    var old = Values(entry, original: true);
                    _pending.Add(new PendingAudit(entry, AuditAction.Deleted, old, null, old));
                    break;
            }
        }

        return _pending.Count > 0 && context.Database.CurrentTransaction is null;
    }

    // ---------- after the save ----------

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        if (eventData.Context is { } context && !_writingAudit && _pending is { Count: > 0 })
        {
            try
            {
                context.Set<AuditLog>().AddRange(BuildLogs(context, ShopIdResolver.Sync(context)).GetAwaiter().GetResult());
                _writingAudit = true;
                context.SaveChanges();
                _ownTransaction?.Commit();
            }
            finally
            {
                Reset();
            }
        }
        return result;
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        if (eventData.Context is { } context && !_writingAudit && _pending is { Count: > 0 })
        {
            try
            {
                context.Set<AuditLog>().AddRange(await BuildLogs(context, ShopIdResolver.Async(context, cancellationToken)));
                _writingAudit = true;
                await context.SaveChangesAsync(cancellationToken);
                if (_ownTransaction is not null)
                    await _ownTransaction.CommitAsync(cancellationToken);
            }
            finally
            {
                Reset();
            }
        }
        return result;
    }

    // A failed or cancelled save: the caller sees the exception; drop our transaction (rolls back) and state.
    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        if (!_writingAudit) Reset();
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        if (!_writingAudit) Reset();
        return Task.CompletedTask;
    }

    public override void SaveChangesCanceled(DbContextEventData eventData)
    {
        if (!_writingAudit) Reset();
    }

    public override Task SaveChangesCanceledAsync(DbContextEventData eventData, CancellationToken cancellationToken = default)
    {
        if (!_writingAudit) Reset();
        return Task.CompletedTask;
    }

    private void Reset()
    {
        _ownTransaction?.Dispose();   // not committed = rolled back
        _ownTransaction = null;
        _pending = null;
        _writingAudit = false;
    }

    private async Task<List<AuditLog>> BuildLogs(DbContext context, ShopIdResolver shops)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var logs = new List<AuditLog>(_pending!.Count);

        foreach (var pending in _pending)
        {
            var newValues = pending.NewValues;
            var snapshot = pending.Snapshot;
            if (pending.Action == AuditAction.Added)
            {
                newValues = Values(pending.Entry, original: false);
                snapshot = newValues;
            }

            logs.Add(new AuditLog
            {
                // A Shop row is its own tenant.
                ShopId = pending.Entry.Entity is Shop ? (int)snapshot!["Id"]! : await shops.ShopIdOf(snapshot!),
                EntityName = EntityNameOf(pending.Entry),
                EntityId = KeyOf(pending.Entry, snapshot!),
                Action = pending.Action,
                UserId = currentUser.UserId,
                TimestampUtc = now,
                OldValues = Serialize(pending.OldValues),
                NewValues = Serialize(newValues is null ? null : Without(newValues, "Id"))
            });
        }

        return logs;
    }

    private static bool IsAudited(EntityEntry entry) =>
        entry.Metadata.HasSharedClrType
            ? AuditedJoinTables.Contains(entry.Metadata.Name)
            : AuditedTypes.Contains(entry.Metadata.ClrType);

    /// <summary>The class name, or the table name for a join table (its CLR type is just a dictionary).</summary>
    private static string EntityNameOf(EntityEntry entry) =>
        entry.Metadata.HasSharedClrType ? entry.Metadata.Name : entry.Metadata.ClrType.Name;

    private static Dictionary<string, object?> Values(EntityEntry entry, bool original) =>
        entry.Properties
            .Where(p => !NotRecorded.Contains(p.Metadata.Name))
            .ToDictionary(p => p.Metadata.Name, p => original ? p.OriginalValue : p.CurrentValue);

    private static string KeyOf(EntityEntry entry, Dictionary<string, object?> values) =>
        string.Join(",", entry.Metadata.FindPrimaryKey()!.Properties.Select(p => values[p.Name]));

    private static Dictionary<string, object?> Without(Dictionary<string, object?> values, string name) =>
        values.Where(v => v.Key != name).ToDictionary();

    private static string? Serialize(Dictionary<string, object?>? values) =>
        values is null ? null : JsonSerializer.Serialize(values, Json);

    /// <summary>
    /// The shop an audited row belongs to: its own ShopId, or via its staff member (WorkingHours, TimeOff)
    /// or department (Service). Looks at tracked entities first, then the database; cached per save.
    /// </summary>
    private sealed class ShopIdResolver
    {
        private readonly DbContext _context;
        private readonly Func<IQueryable<int>, Task<int>> _single;
        private readonly Dictionary<(Type, int), int> _cache = [];

        private ShopIdResolver(DbContext context, Func<IQueryable<int>, Task<int>> single)
        {
            _context = context;
            _single = single;
        }

        public static ShopIdResolver Sync(DbContext context) => new(context, q => Task.FromResult(q.First()));

        public static ShopIdResolver Async(DbContext context, CancellationToken ct) => new(context, q => q.FirstAsync(ct));

        public async Task<int> ShopIdOf(Dictionary<string, object?> values)
        {
            if (values.TryGetValue("ShopId", out var shopId) && shopId is int id)
                return id;
            if (values.TryGetValue("StaffId", out var staffId) && staffId is int sid)
                return await Parent<Staff>(sid, s => s.ShopId);
            if (values.TryGetValue("DepartmentId", out var departmentId) && departmentId is int did)
                return await Parent<Department>(did, d => d.ShopId);
            return 0;
        }

        private async Task<int> Parent<T>(int id, Func<T, int> shopOf) where T : class
        {
            if (_cache.TryGetValue((typeof(T), id), out var cached))
                return cached;

            var tracked = _context.ChangeTracker.Entries<T>()
                .FirstOrDefault(e => Equals(e.Property("Id").CurrentValue, id))?.Entity;
            var shopId = tracked is not null
                ? shopOf(tracked)
                // Tenant filter ignored: this only reads the owner of a row being saved (the seed has no current shop).
                : await _single(_context.Set<T>().AsNoTracking()
                    .IgnoreQueryFilters([TenantFilter.Name])
                    .Where(e => EF.Property<int>(e, "Id") == id)
                    .Select(e => EF.Property<int>(e, "ShopId")));

            _cache[(typeof(T), id)] = shopId;
            return shopId;
        }
    }
}

using BarberBooking.Application.Common;
using BarberBooking.Domain.Entities;
using BarberBooking.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace BarberBooking.Infrastructure.Persistence;

/// <summary>
/// The one database. Derives from IdentityUserContext so the Identity tables (AspNetUsers, -UserClaims,
/// -UserLogins, -UserTokens) live here too. "User" context, not IdentityDbContext: no AspNetRoles tables,
/// because a user's role comes from Staff.Role (one source of truth), not from a second role store.
/// </summary>
public class BarberBookingDbContext(DbContextOptions<BarberBookingDbContext> options, ICurrentShop currentShop)
    : IdentityUserContext<AppUser, int>(options), IApplicationDbContext
{
    /// <summary>
    /// Read by the tenant query filters each time a query runs (EF sends it as a SQL parameter), so one
    /// cached model serves every shop. Null = no shop: "ShopId = NULL" matches no row.
    /// </summary>
    private int? CurrentShopId => currentShop.ShopId;

    public DbSet<Shop> Shops => Set<Shop>();
    public DbSet<Department> Departments => Set<Department>();
    public DbSet<OpeningHours> OpeningHours => Set<OpeningHours>();
    public DbSet<Staff> Staff => Set<Staff>();
    public DbSet<WorkingHours> WorkingHours => Set<WorkingHours>();
    public DbSet<TimeOff> TimeOffs => Set<TimeOff>();
    public DbSet<Service> Services => Set<Service>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Appointment> Appointments => Set<Appointment>();
    public DbSet<GalleryImage> GalleryImages => Set<GalleryImage>();
    public DbSet<StaffInvitation> StaffInvitations => Set<StaffInvitation>();
    public DbSet<UploadedImage> UploadedImages => Set<UploadedImage>();
    public DbSet<EmailMessage> EmailMessages => Set<EmailMessage>();

    /// <summary>Written by AuditSaveChangesInterceptor only; not part of IApplicationDbContext.</summary>
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        // Identity's own mapping first (keys, indexes, lengths of the AspNet* tables).
        base.OnModelCreating(modelBuilder);

        // Picks up every IEntityTypeConfiguration<T> in this assembly (Persistence/Configurations).
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(BarberBookingDbContext).Assembly);

        AddTenantFilters(modelBuilder);
    }

    /// <summary>
    /// Shop isolation: every query on a tenant-owned entity gets "AND ShopId = @currentShop" automatically,
    /// also inside Include()s and navigations in projections. Entities without their own ShopId go through
    /// their parent (Service -> Department, WorkingHours/TimeOff -> Staff). Shop itself is not filtered: it is
    /// the list of tenants (public pages look a shop up by slug); staff code selects it by ICurrentShop.
    /// A named filter (EF Core 10), so the rare bypass can say which filter it ignores.
    /// </summary>
    private void AddTenantFilters(ModelBuilder modelBuilder)
    {
        const string tenant = TenantFilter.Name;
        modelBuilder.Entity<Department>().HasQueryFilter(tenant, d => d.ShopId == CurrentShopId);
        modelBuilder.Entity<OpeningHours>().HasQueryFilter(tenant, o => o.ShopId == CurrentShopId);
        modelBuilder.Entity<Staff>().HasQueryFilter(tenant, s => s.ShopId == CurrentShopId);
        modelBuilder.Entity<Customer>().HasQueryFilter(tenant, c => c.ShopId == CurrentShopId);
        modelBuilder.Entity<Appointment>().HasQueryFilter(tenant, a => a.ShopId == CurrentShopId);
        modelBuilder.Entity<GalleryImage>().HasQueryFilter(tenant, g => g.ShopId == CurrentShopId);
        modelBuilder.Entity<AuditLog>().HasQueryFilter(tenant, a => a.ShopId == CurrentShopId);
        modelBuilder.Entity<StaffInvitation>().HasQueryFilter(tenant, i => i.ShopId == CurrentShopId);
        modelBuilder.Entity<EmailMessage>().HasQueryFilter(tenant, m => m.ShopId == CurrentShopId);
        modelBuilder.Entity<UploadedImage>().HasQueryFilter(tenant, i => i.ShopId == CurrentShopId);
        modelBuilder.Entity<Service>().HasQueryFilter(tenant, s => s.Department.ShopId == CurrentShopId);
        modelBuilder.Entity<WorkingHours>().HasQueryFilter(tenant, w => w.Staff.ShopId == CurrentShopId);
        modelBuilder.Entity<TimeOff>().HasQueryFilter(tenant, t => t.Staff.ShopId == CurrentShopId);
    }
}

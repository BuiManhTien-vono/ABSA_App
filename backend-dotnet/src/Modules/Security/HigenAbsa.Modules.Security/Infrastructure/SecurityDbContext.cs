using Microsoft.EntityFrameworkCore;
using HigenAbsa.Modules.Security.Domain;
using HigenAbsa.SharedKernel.Tenancy;

namespace HigenAbsa.Modules.Security.Infrastructure;

public class SecurityDbContext : DbContext
{
    public const string SchemaName = "security";
    private readonly ITenantProvider? _tenantProvider;

    public SecurityDbContext(
        DbContextOptions<SecurityDbContext> options,
        ITenantProvider? tenantProvider = null) : base(options)
    {
        _tenantProvider = tenantProvider;
    }

    public Guid CurrentTenantId => _tenantProvider?.CurrentTenantId ?? TenantConstants.DefaultTenantId;

    public DbSet<Tenant> Tenants => Set<Tenant>();
    public DbSet<SystemUser> SystemUsers => Set<SystemUser>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<TenantSetting> TenantSettings => Set<TenantSetting>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema(SchemaName);

        modelBuilder.Entity<Tenant>(entity =>
        {
            entity.ToTable("Tenants", SchemaName);
            entity.HasKey(e => e.Id);
            entity.Property(e => e.Name).HasMaxLength(200).IsRequired();
            entity.Property(e => e.PlanTier).HasMaxLength(50).IsRequired();
        });

        var seedTimestamp = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        modelBuilder.Entity<Tenant>().HasData(new Tenant
        {
            Id = TenantConstants.DefaultTenantId,
            Name = "HIGEN Default Tenant",
            PlanTier = "ENTERPRISE",
            IsActive = true,
            QuotaPerMonth = 100000,
            UsedQuotaThisMonth = 0,
            QuotaPeriodStart = seedTimestamp,
            CreatedAt = seedTimestamp
        });

        modelBuilder.Entity<SystemUser>(entity =>
        {
            entity.ToTable("SystemUsers", SchemaName);
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.Email).IsUnique();
            entity.HasIndex(e => e.TenantId);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.ToTable("RefreshTokens", SchemaName);
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.Token).IsUnique();
            entity.HasIndex(e => new { e.UserId, e.IsRevoked });
            entity.HasIndex(e => e.TenantId);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
            entity.HasOne(e => e.User)
                  .WithMany()
                  .HasForeignKey(e => e.UserId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<TenantSetting>(entity =>
        {
            entity.ToTable("TenantSettings", SchemaName);
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.TenantId).IsUnique();
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });
    }
}

using Microsoft.EntityFrameworkCore;
using HigenAbsa.Modules.CoreSync.Domain;
using HigenAbsa.SharedKernel.Tenancy;

namespace HigenAbsa.Modules.CoreSync.Infrastructure;

public class CoreSyncDbContext : DbContext
{
    public const string SchemaName = "coresync";
    private readonly ITenantProvider? _tenantProvider;

    public CoreSyncDbContext(
        DbContextOptions<CoreSyncDbContext> options,
        ITenantProvider? tenantProvider = null) : base(options)
    {
        _tenantProvider = tenantProvider;
    }

    public Guid CurrentTenantId => _tenantProvider?.CurrentTenantId ?? TenantConstants.DefaultTenantId;

    public DbSet<Platform> Platforms => Set<Platform>();
    public DbSet<StoreConnection> StoreConnections => Set<StoreConnection>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Review> Reviews => Set<Review>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema(SchemaName);

        modelBuilder.Entity<Platform>(entity =>
        {
            entity.ToTable("Platforms", SchemaName);
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.Code).IsUnique();
        });

        modelBuilder.Entity<StoreConnection>(entity =>
        {
            entity.ToTable("StoreConnections", SchemaName);
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.TenantId);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
            entity.HasOne(e => e.Platform)
                  .WithMany(p => p.Stores)
                  .HasForeignKey(e => e.PlatformId)
                  .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Product>(entity =>
        {
            entity.ToTable("Products", SchemaName);
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.TenantId);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
            entity.HasOne(e => e.Store)
                  .WithMany(s => s.Products)
                  .HasForeignKey(e => e.StoreId)
                  .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Customer>(entity =>
        {
            entity.ToTable("Customers", SchemaName);
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.TenantId);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<Review>(entity =>
        {
            entity.ToTable("Reviews", SchemaName);
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.TenantId, e.PlatformReviewId }).IsUnique();
            entity.HasIndex(e => new { e.StoreId, e.Status, e.Rating });
            entity.HasIndex(e => e.ReviewCreatedAt);
            entity.HasIndex(e => e.TenantId);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);

            entity.HasOne(e => e.Store)
                  .WithMany(s => s.Reviews)
                  .HasForeignKey(e => e.StoreId)
                  .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(e => e.Product)
                  .WithMany()
                  .HasForeignKey(e => e.ProductId)
                  .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(e => e.Customer)
                  .WithMany()
                  .HasForeignKey(e => e.CustomerId)
                  .OnDelete(DeleteBehavior.SetNull);
        });

        // Seed Platforms (static timestamp required for deterministic EF Core migrations)
        var seedTimestamp = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        modelBuilder.Entity<Platform>().HasData(
            new Platform { Id = 1, Code = "SHOPEE", Name = "Shopee Việt Nam", IsActive = true, CreatedAt = seedTimestamp },
            new Platform { Id = 2, Code = "LAZADA", Name = "Lazada Việt Nam", IsActive = true, CreatedAt = seedTimestamp },
            new Platform { Id = 3, Code = "TIKI", Name = "Tiki", IsActive = true, CreatedAt = seedTimestamp },
            new Platform { Id = 4, Code = "TIKTOK_SHOP", Name = "TikTok Shop Việt Nam", IsActive = true, CreatedAt = seedTimestamp }
        );
    }
}

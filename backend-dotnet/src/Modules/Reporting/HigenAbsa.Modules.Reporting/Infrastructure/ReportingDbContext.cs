using Microsoft.EntityFrameworkCore;
using HigenAbsa.Modules.Reporting.Domain;
using HigenAbsa.SharedKernel.Tenancy;

namespace HigenAbsa.Modules.Reporting.Infrastructure;

public class ReportingDbContext(
    DbContextOptions<ReportingDbContext> options,
    ITenantProvider? tenantProvider = null) : DbContext(options)
{
    public const string SchemaName = "reporting";
    private readonly ITenantProvider? _tenantProvider = tenantProvider;

    public Guid CurrentTenantId => _tenantProvider?.CurrentTenantId ?? TenantConstants.DefaultTenantId;

    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<DailyPlatformSummary> DailyPlatformSummaries => Set<DailyPlatformSummary>();

    // Read-only query projections for high-performance dashboard analytics
    public DbSet<ReadReview> ReadReviews => Set<ReadReview>();
    public DbSet<ReadProduct> ReadProducts => Set<ReadProduct>();
    public DbSet<ReadStoreConnection> ReadStores => Set<ReadStoreConnection>();
    public DbSet<ReadPlatform> ReadPlatforms => Set<ReadPlatform>();
    public DbSet<ReadCustomer> ReadCustomers => Set<ReadCustomer>();
    public DbSet<ReadReviewAIAnalysis> ReadAnalyses => Set<ReadReviewAIAnalysis>();
    public DbSet<ReadReviewAspect> ReadAspects => Set<ReadReviewAspect>();
    public DbSet<ReadReviewKeyword> ReadKeywords => Set<ReadReviewKeyword>();
    public DbSet<ReadTicket> ReadTickets => Set<ReadTicket>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema(SchemaName);

        modelBuilder.Entity<AuditLog>(entity =>
        {
            entity.ToTable("AuditLogs", SchemaName);
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.UserId);
            entity.HasIndex(e => e.CreatedAt);
            entity.HasIndex(e => e.TenantId);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<DailyPlatformSummary>(entity =>
        {
            entity.ToTable("DailyPlatformSummaries", SchemaName);
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.TenantId, e.SummaryDate, e.PlatformCode }).IsUnique();
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        // Configure tenant-isolated read projections
        modelBuilder.Entity<ReadReview>(entity =>
        {
            entity.ToTable("Reviews", "coresync", t => t.ExcludeFromMigrations());
            entity.HasKey(e => e.Id);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<ReadProduct>(entity =>
        {
            entity.ToTable("Products", "coresync", t => t.ExcludeFromMigrations());
            entity.HasKey(e => e.Id);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<ReadStoreConnection>(entity =>
        {
            entity.ToTable("StoreConnections", "coresync", t => t.ExcludeFromMigrations());
            entity.HasKey(e => e.Id);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<ReadPlatform>(entity =>
        {
            entity.ToTable("Platforms", "coresync", t => t.ExcludeFromMigrations());
            entity.HasKey(e => e.Id);
        });

        modelBuilder.Entity<ReadCustomer>(entity =>
        {
            entity.ToTable("Customers", "coresync", t => t.ExcludeFromMigrations());
            entity.HasKey(e => e.Id);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<ReadReviewAIAnalysis>(entity =>
        {
            entity.ToTable("ReviewAIAnalysis", "inference", t => t.ExcludeFromMigrations());
            entity.HasKey(e => e.Id);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<ReadReviewAspect>(entity =>
        {
            entity.ToTable("ReviewAspects", "inference", t => t.ExcludeFromMigrations());
            entity.HasKey(e => e.Id);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<ReadReviewKeyword>(entity =>
        {
            entity.ToTable("ReviewKeywords", "inference", t => t.ExcludeFromMigrations());
            entity.HasKey(e => e.Id);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<ReadTicket>(entity =>
        {
            entity.ToTable("Tickets", "engagement", t => t.ExcludeFromMigrations());
            entity.HasKey(e => e.Id);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });
    }
}

public class ReadReview : ITenantEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; } = TenantConstants.DefaultTenantId;
    public Guid? StoreId { get; set; }
    public Guid? ProductId { get; set; }
    public Guid? CustomerId { get; set; }
    public byte Rating { get; set; }
    public string CommentText { get; set; } = "";
    public DateTimeOffset ReviewCreatedAt { get; set; }
    public string Status { get; set; } = "PENDING";
}

public class ReadProduct : ITenantEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; } = TenantConstants.DefaultTenantId;
    public Guid StoreId { get; set; }
    public string Name { get; set; } = "";
    public string? Sku { get; set; }
}

public class ReadStoreConnection : ITenantEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; } = TenantConstants.DefaultTenantId;
    public string StoreName { get; set; } = "";
    public int PlatformId { get; set; }
    public string Status { get; set; } = "";
}

public class ReadPlatform
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
}

public class ReadCustomer : ITenantEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; } = TenantConstants.DefaultTenantId;
    [System.ComponentModel.DataAnnotations.Schema.Column("DisplayName")]
    public string? Name { get; set; }
}

public class ReadReviewAIAnalysis : ITenantEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; } = TenantConstants.DefaultTenantId;
    public Guid ReviewId { get; set; }
    public string OverallSentiment { get; set; } = "POS";
    public float SentimentScore { get; set; }
    public string? RootCause { get; set; }
    public string? BusinessRecommendation { get; set; }
    public DateTimeOffset ProcessedAt { get; set; }
}

public class ReadReviewAspect : ITenantEntity
{
    public long Id { get; set; }
    public Guid TenantId { get; set; } = TenantConstants.DefaultTenantId;
    public Guid ReviewId { get; set; }
    public string MacroCategory { get; set; } = "";
    public string MicroAspect { get; set; } = "";
    public string Sentiment { get; set; } = "POS";
}

public class ReadReviewKeyword : ITenantEntity
{
    public long Id { get; set; }
    public Guid TenantId { get; set; } = TenantConstants.DefaultTenantId;
    public Guid ReviewId { get; set; }
    public string Keyword { get; set; } = "";
    public float Weight { get; set; }
}

public class ReadTicket : ITenantEntity
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; } = TenantConstants.DefaultTenantId;
    public Guid StoreId { get; set; }
    public Guid ReviewId { get; set; }
    public string Title { get; set; } = "";
    public string? CustomerName { get; set; }
    public string Status { get; set; } = "OPEN";
    public string Priority { get; set; } = "MEDIUM";
    public DateTimeOffset? DueAt { get; set; }
    public bool IsSlaBreached { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? ResolvedAt { get; set; }
}

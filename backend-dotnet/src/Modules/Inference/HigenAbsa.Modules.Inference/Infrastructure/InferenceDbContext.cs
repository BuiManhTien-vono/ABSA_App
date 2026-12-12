using Microsoft.EntityFrameworkCore;
using HigenAbsa.Modules.Inference.Domain;
using HigenAbsa.SharedKernel.Tenancy;

namespace HigenAbsa.Modules.Inference.Infrastructure;

public class InferenceDbContext : DbContext
{
    public const string SchemaName = "inference";
    private readonly ITenantProvider? _tenantProvider;

    public InferenceDbContext(
        DbContextOptions<InferenceDbContext> options,
        ITenantProvider? tenantProvider = null) : base(options)
    {
        _tenantProvider = tenantProvider;
    }

    public Guid CurrentTenantId => _tenantProvider?.CurrentTenantId ?? TenantConstants.DefaultTenantId;

    public DbSet<ReviewAIAnalysis> ReviewAIAnalyses => Set<ReviewAIAnalysis>();
    public DbSet<ReviewAspect> ReviewAspects => Set<ReviewAspect>();
    public DbSet<ReviewKeyword> ReviewKeywords => Set<ReviewKeyword>();
    public DbSet<LabelFeedback> LabelFeedbacks => Set<LabelFeedback>();
    public DbSet<ExcelBatchJob> ExcelBatchJobs => Set<ExcelBatchJob>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema(SchemaName);

        modelBuilder.Entity<ReviewAIAnalysis>(entity =>
        {
            entity.ToTable("ReviewAIAnalysis", SchemaName);
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.ReviewId).IsUnique();
            entity.HasIndex(e => e.OverallSentiment);
            entity.HasIndex(e => e.TenantId);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<ReviewAspect>(entity =>
        {
            entity.ToTable("ReviewAspects", SchemaName);
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.ReviewId);
            entity.HasIndex(e => e.MacroCategory);
            entity.HasIndex(e => e.TenantId);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<ReviewKeyword>(entity =>
        {
            entity.ToTable("ReviewKeywords", SchemaName);
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.ReviewId);
            entity.HasIndex(e => e.Keyword);
            entity.HasIndex(e => e.TenantId);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<LabelFeedback>(entity =>
        {
            entity.ToTable("LabelFeedbacks", SchemaName);
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.CorrectedOverall);
            entity.HasIndex(e => e.ExportedForTraining);
            entity.HasIndex(e => e.TenantId);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });

        modelBuilder.Entity<ExcelBatchJob>(entity =>
        {
            entity.ToTable("ExcelBatchJobs", SchemaName);
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.Status);
            entity.HasIndex(e => e.TenantId);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
        });
    }
}

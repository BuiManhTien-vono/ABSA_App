using Microsoft.EntityFrameworkCore;
using HigenAbsa.Modules.Engagement.Domain;
using HigenAbsa.SharedKernel.Tenancy;

namespace HigenAbsa.Modules.Engagement.Infrastructure;

public class EngagementDbContext(
    DbContextOptions<EngagementDbContext> options,
    ITenantProvider? tenantProvider = null) : DbContext(options)
{
    public const string SchemaName = "engagement";
    private readonly ITenantProvider? _tenantProvider = tenantProvider;

    public Guid CurrentTenantId => _tenantProvider?.CurrentTenantId ?? TenantConstants.DefaultTenantId;

    public DbSet<ResponseTemplate> ResponseTemplates => Set<ResponseTemplate>();
    public DbSet<AutomationRule> AutomationRules => Set<AutomationRule>();
    public DbSet<ReviewResponse> ReviewResponses => Set<ReviewResponse>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<TicketComment> TicketComments => Set<TicketComment>();
    public DbSet<Notification> Notifications => Set<Notification>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema(SchemaName);

        modelBuilder.Entity<ResponseTemplate>(entity =>
        {
            entity.ToTable("ResponseTemplates", SchemaName);
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.TenantId);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
            entity.Property(e => e.Title).HasMaxLength(200).IsRequired();
            entity.Property(e => e.ContentTemplate).IsRequired();
        });

        modelBuilder.Entity<AutomationRule>(entity =>
        {
            entity.ToTable("AutomationRules", SchemaName);
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.TenantId);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
            entity.Property(e => e.RuleName).HasMaxLength(200).IsRequired();
        });

        modelBuilder.Entity<ReviewResponse>(entity =>
        {
            entity.ToTable("ReviewResponses", SchemaName);
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.ReviewId);
            entity.HasIndex(e => e.TenantId);
            entity.HasIndex(e => new { e.TenantId, e.ReviewId })
                .IsUnique()
                .HasFilter("[ResponseType] = 'AUTOMATIC'")
                .HasDatabaseName("IX_ReviewResponses_TenantId_ReviewId_Auto");
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
            entity.Property(e => e.ResponseText).IsRequired();
        });

        modelBuilder.Entity<Ticket>(entity =>
        {
            entity.ToTable("Tickets", SchemaName);
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.AssignedToUserId, e.Status });
            entity.HasIndex(e => new { e.Status, e.IsSlaBreached, e.DueAt });
            entity.HasIndex(e => e.TenantId);
            entity.HasIndex(e => new { e.TenantId, e.ReviewId }).IsUnique();
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
            entity.Property(e => e.Title).HasMaxLength(255).IsRequired();
        });

        modelBuilder.Entity<TicketComment>(entity =>
        {
            entity.ToTable("TicketComments", SchemaName);
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.TenantId, e.TicketId, e.CreatedAt });
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
            entity.Property(e => e.AuthorName).HasMaxLength(200).IsRequired();
            entity.Property(e => e.Content).HasMaxLength(2000).IsRequired();
        });

        modelBuilder.Entity<Notification>(entity =>
        {
            entity.ToTable("Notifications", SchemaName);
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => new { e.UserId, e.IsRead, e.CreatedAt });
            entity.HasIndex(e => new { e.StoreId, e.Type, e.CreatedAt });
            entity.HasIndex(e => e.TenantId);
            entity.HasQueryFilter(e => e.TenantId == CurrentTenantId);
            entity.Property(e => e.Type).HasMaxLength(50).IsRequired();
            entity.Property(e => e.Severity).HasMaxLength(20).IsRequired();
            entity.Property(e => e.Title).HasMaxLength(255).IsRequired();
            entity.Property(e => e.Message).IsRequired();
        });
    }
}

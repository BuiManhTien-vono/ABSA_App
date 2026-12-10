using Microsoft.EntityFrameworkCore;

namespace HigenAbsa.Infrastructure.Messaging;

public sealed class OutboxDbContext(DbContextOptions<OutboxDbContext> options) : DbContext(options)
{
    public const string SchemaName = "messaging";

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(SchemaName);

        modelBuilder.Entity<OutboxMessage>(entity =>
        {
            entity.ToTable("OutboxMessages");
            entity.HasKey(e => e.Id);
            entity.HasIndex(e => e.EventId).IsUnique();
            entity.HasIndex(e => new { e.IsDeadLettered, e.ProcessedOnUtc, e.NextRetryAtUtc });
            entity.Property(e => e.EventType).HasMaxLength(500).IsRequired();
            entity.Property(e => e.PayloadJson).IsRequired();
            entity.Property(e => e.LastError).HasMaxLength(2000);
            entity.Property(e => e.LockedBy).HasMaxLength(128);
        });
    }
}


using HigenAbsa.Modules.Reporting.Domain;
using HigenAbsa.Modules.Reporting.Infrastructure;
using HigenAbsa.SharedKernel.Auditing;
using HigenAbsa.SharedKernel.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace HigenAbsa.Modules.Reporting.Application.Services;

/// <summary>
/// P1-BE-04: Hiện thực IAuditTrailSink — ghi audit CUD tự động vào reporting.AuditLogs bằng một DI scope riêng
/// (không dùng chung DbContext với giao dịch nghiệp vụ nên không gây đệ quy / không làm hỏng giao dịch chính).
/// </summary>
public sealed class ReportingAuditTrailSink(IServiceScopeFactory scopeFactory) : IAuditTrailSink
{
    public async Task WriteAsync(IReadOnlyList<AuditTrailEntry> entries, CancellationToken cancellationToken = default)
    {
        if (entries.Count == 0) return;

        foreach (var group in entries.GroupBy(e => e.TenantId))
        {
            using var scope = scopeFactory.CreateScope();
            using var _ = AmbientTenantContext.Use(group.Key, isSuperAdmin: true);
            var db = scope.ServiceProvider.GetRequiredService<ReportingDbContext>();

            foreach (var e in group)
            {
                db.AuditLogs.Add(new AuditLog
                {
                    Id = Guid.NewGuid(),
                    TenantId = e.TenantId,
                    UserId = e.UserId,
                    Action = e.Action,
                    EntityName = e.EntityName,
                    EntityId = e.EntityId,
                    OldValuesJson = e.OldValuesJson,
                    NewValuesJson = e.NewValuesJson,
                    IpAddress = e.IpAddress,
                    CreatedAt = DateTimeOffset.UtcNow,
                });
            }

            await db.SaveChangesAsync(cancellationToken);
        }
    }
}


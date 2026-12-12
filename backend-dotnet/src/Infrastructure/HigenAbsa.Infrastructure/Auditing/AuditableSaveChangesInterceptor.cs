using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json;
using HigenAbsa.SharedKernel.Auditing;
using HigenAbsa.SharedKernel.Tenancy;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;

namespace HigenAbsa.Infrastructure.Auditing;

/// <summary>
/// P1-BE-04: Tự động ghi audit trail (ADDED / MODIFIED / DELETED) cho các entity trọng yếu kèm OldValuesJson / NewValuesJson.
/// Các trường nhạy cảm luôn được thay bằng "[REDACTED]". Ghi qua <see cref="IAuditTrailSink"/> (Reporting Module hiện thực)
/// SAU KHI SaveChanges thành công nên không làm hỏng giao dịch nghiệp vụ và không gây đệ quy (AuditLog không bị theo dõi).
/// </summary>
public sealed class AuditableSaveChangesInterceptor(
    ICurrentUserAccessor currentUser,
    IAuditTrailSink sink,
    ILogger<AuditableSaveChangesInterceptor> logger) : SaveChangesInterceptor
{
    public const string Redacted = "[REDACTED]";

    public static readonly IReadOnlySet<string> AuditedEntityNames = new HashSet<string>(StringComparer.Ordinal)
    {
        "SystemUser", "Tenant", "StoreConnection", "ResponseTemplate", "AutomationRule", "Ticket",
    };

    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = false };

    private readonly ConditionalWeakTable<DbContext, List<AuditTrailEntry>> _pending = new();

    public override InterceptionResult<int> SavingChanges(DbContextEventData eventData, InterceptionResult<int> result)
    {
        Capture(eventData.Context);
        return base.SavingChanges(eventData, result);
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
    {
        Capture(eventData.Context);
        return base.SavingChangesAsync(eventData, result, cancellationToken);
    }

    public override int SavedChanges(SaveChangesCompletedEventData eventData, int result)
    {
        FlushAsync(eventData.Context, CancellationToken.None).GetAwaiter().GetResult();
        return base.SavedChanges(eventData, result);
    }

    public override async ValueTask<int> SavedChangesAsync(
        SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default)
    {
        await FlushAsync(eventData.Context, cancellationToken);
        return await base.SavedChangesAsync(eventData, result, cancellationToken);
    }

    public override void SaveChangesFailed(DbContextErrorEventData eventData)
    {
        if (eventData.Context != null) _pending.Remove(eventData.Context);
        base.SaveChangesFailed(eventData);
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
    {
        if (eventData.Context != null) _pending.Remove(eventData.Context);
        return base.SaveChangesFailedAsync(eventData, cancellationToken);
    }

    private void Capture(DbContext? context)
    {
        if (context == null) return;
        _pending.Remove(context);

        List<AuditTrailEntry>? entries = null;
        var userId = currentUser.UserId;
        var ip = currentUser.IpAddress;

        foreach (var entry in context.ChangeTracker.Entries())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;
            if (!AuditedEntityNames.Contains(entry.Metadata.ClrType.Name)) continue;

            var audit = BuildEntry(entry, userId, ip);
            if (audit == null) continue;
            (entries ??= []).Add(audit);
        }

        if (entries is { Count: > 0 }) _pending.Add(context, entries);
    }

    private async Task FlushAsync(DbContext? context, CancellationToken cancellationToken)
    {
        if (context == null || !_pending.TryGetValue(context, out var entries)) return;
        _pending.Remove(context);

        try
        {
            await sink.WriteAsync(entries, cancellationToken);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Không thể ghi {Count} bản ghi audit trail (nghiệp vụ chính vẫn thành công).", entries.Count);
        }
    }

    internal static AuditTrailEntry? BuildEntry(EntityEntry entry, Guid? userId, string? ip)
    {
        var clr = entry.Metadata.ClrType;
        string action;
        Dictionary<string, object?>? oldValues = null;
        Dictionary<string, object?>? newValues = null;

        switch (entry.State)
        {
            case EntityState.Added:
                action = "ADDED";
                newValues = Snapshot(entry, entry.CurrentValues, clr, onlyModified: false);
                break;
            case EntityState.Deleted:
                action = "DELETED";
                oldValues = Snapshot(entry, entry.OriginalValues, clr, onlyModified: false);
                break;
            case EntityState.Modified:
                action = "MODIFIED";
                oldValues = [];
                newValues = [];
                foreach (var prop in entry.Properties)
                {
                    if (!prop.IsModified || prop.Metadata.IsPrimaryKey()) continue;
                    var name = prop.Metadata.Name;
                    if (name == "UpdatedAt") continue;
                    if (Equals(prop.OriginalValue, prop.CurrentValue)) continue;

                    var sensitive = IsSensitive(clr, name);
                    oldValues[name] = Mask(sensitive, prop.OriginalValue);
                    newValues[name] = Mask(sensitive, prop.CurrentValue);
                }
                if (newValues.Count == 0) return null;
                break;
            default:
                return null;
        }

        var idProp = entry.Properties.FirstOrDefault(p => p.Metadata.IsPrimaryKey());
        var entityId = (idProp?.CurrentValue ?? idProp?.OriginalValue)?.ToString();

        Guid tenantId;
        if (entry.Entity is ITenantEntity te) tenantId = te.TenantId;
        else if (idProp?.CurrentValue is Guid gid && clr.Name == "Tenant") tenantId = gid;
        else tenantId = TenantConstants.DefaultTenantId;

        return new AuditTrailEntry(
            tenantId, userId, action, clr.Name, entityId,
            oldValues is { Count: > 0 } ? JsonSerializer.Serialize(oldValues, JsonOptions) : null,
            newValues is { Count: > 0 } ? JsonSerializer.Serialize(newValues, JsonOptions) : null,
            ip);
    }

    private static Dictionary<string, object?> Snapshot(
        EntityEntry entry, PropertyValues values, Type clr, bool onlyModified)
    {
        var dict = new Dictionary<string, object?>();
        foreach (var prop in entry.Metadata.GetProperties())
        {
            var name = prop.Name;
            dict[name] = Mask(IsSensitive(clr, name), values[prop]);
        }
        return dict;
    }

    private static object? Mask(bool sensitive, object? value)
        => sensitive ? (value == null ? null : Redacted) : value;

    public static bool IsSensitive(Type clrType, string propertyName)
    {
        var info = clrType.GetProperty(propertyName, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        if (info?.GetCustomAttribute<AuditSensitiveAttribute>() != null) return true;
        return IsSensitiveName(propertyName);
    }

    public static bool IsSensitiveName(string name)
    {
        if (name.Contains("Password", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.Contains("Secret", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.Contains("ApiKey", StringComparison.OrdinalIgnoreCase)) return true;
        if (name.Contains("Token", StringComparison.OrdinalIgnoreCase))
        {
            // Metadata thời hạn (TokenExpiresAt) không nhạy cảm.
            return !name.Contains("Expire", StringComparison.OrdinalIgnoreCase);
        }
        return false;
    }
}


using System.Text.Json;
using HigenAbsa.SharedKernel.Events;
using HigenAbsa.SharedKernel.Tenancy;

namespace HigenAbsa.Infrastructure.Messaging;

public static class IntegrationEventSerializer
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = null,
        PropertyNameCaseInsensitive = true
    };

    private static readonly IReadOnlyDictionary<string, Type> KnownTypes = new Dictionary<string, Type>(StringComparer.OrdinalIgnoreCase)
    {
        [nameof(ReviewCreatedIntegrationEvent)] = typeof(ReviewCreatedIntegrationEvent),
        [typeof(ReviewCreatedIntegrationEvent).FullName!] = typeof(ReviewCreatedIntegrationEvent),
        [nameof(ReviewAnalyzedIntegrationEvent)] = typeof(ReviewAnalyzedIntegrationEvent),
        [typeof(ReviewAnalyzedIntegrationEvent).FullName!] = typeof(ReviewAnalyzedIntegrationEvent),
        [nameof(NegativeReviewDetectedIntegrationEvent)] = typeof(NegativeReviewDetectedIntegrationEvent),
        [typeof(NegativeReviewDetectedIntegrationEvent).FullName!] = typeof(NegativeReviewDetectedIntegrationEvent),
        [nameof(UserAuditIntegrationEvent)] = typeof(UserAuditIntegrationEvent),
        [typeof(UserAuditIntegrationEvent).FullName!] = typeof(UserAuditIntegrationEvent)
    };

    public static TEvent StampTenant<TEvent>(TEvent evt, Guid tenantId)
        where TEvent : class, IIntegrationEvent =>
        evt switch
        {
            ReviewCreatedIntegrationEvent e => (e with { TenantId = tenantId }) as TEvent ?? evt,
            ReviewAnalyzedIntegrationEvent e => (e with { TenantId = tenantId }) as TEvent ?? evt,
            NegativeReviewDetectedIntegrationEvent e => (e with { TenantId = tenantId }) as TEvent ?? evt,
            UserAuditIntegrationEvent e => (e with { TenantId = tenantId }) as TEvent ?? evt,
            _ => evt
        };

    public static string Serialize<TEvent>(TEvent evt) where TEvent : class, IIntegrationEvent =>
        JsonSerializer.Serialize(evt, evt.GetType(), JsonOptions);

    public static Type ResolveType(string eventType)
    {
        if (KnownTypes.TryGetValue(eventType, out var known))
            return known;

        var type = Type.GetType(eventType, throwOnError: false)
            ?? typeof(IIntegrationEvent).Assembly.GetType(eventType, throwOnError: false);

        return type ?? throw new InvalidOperationException($"Unknown integration event type '{eventType}'.");
    }

    public static object Deserialize(string eventType, string payloadJson, Guid fallbackTenantId)
    {
        var type = ResolveType(eventType);
        var evt = JsonSerializer.Deserialize(payloadJson, type, JsonOptions)
            ?? throw new InvalidOperationException($"Failed to deserialize integration event '{eventType}'.");

        if (evt is IIntegrationEvent typed && typed.TenantId == TenantConstants.DefaultTenantId && fallbackTenantId != TenantConstants.DefaultTenantId)
        {
            return typed switch
            {
                ReviewCreatedIntegrationEvent e => e with { TenantId = fallbackTenantId },
                ReviewAnalyzedIntegrationEvent e => e with { TenantId = fallbackTenantId },
                NegativeReviewDetectedIntegrationEvent e => e with { TenantId = fallbackTenantId },
                UserAuditIntegrationEvent e => e with { TenantId = fallbackTenantId },
                _ => evt
            };
        }

        return evt;
    }
}


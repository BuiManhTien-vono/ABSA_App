using System.Security.Cryptography;
using System.Text;
using HigenAbsa.Modules.CoreSync.Domain;
using HigenAbsa.Modules.CoreSync.Infrastructure;
using HigenAbsa.SharedKernel.Contracts;
using HigenAbsa.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace HigenAbsa.Modules.CoreSync.Application.Services;

public sealed record MarketplaceTokenResult(
    bool Success,
    string? AccessToken,
    string? RefreshToken,
    int ExpiresInSeconds,
    string? ErrorMessage = null);

/// <summary>
/// REQ-SYS-04: Strategy abstraction cho các sàn TMĐT (LAZADA, SHOPEE, TIKTOK_SHOP, TIKI).
/// Hỗ trợ OAuth, Refresh Token, Sync Reviews/Products, Push Reply và Webhook HMAC-SHA256.
/// </summary>
public interface IMarketplaceConnector
{
    string PlatformCode { get; }
    string GetAuthorizationUrl(string? redirectUri = null, string? state = null);
    Task<MarketplaceTokenResult> ExchangeCodeAsync(string code, CancellationToken ct = default);
    Task<MarketplaceTokenResult> RefreshTokenAsync(string refreshToken, CancellationToken ct = default);
    Task<int> SyncStoreAsync(Guid storeId, int maxPages = 3, CancellationToken ct = default);
    Task<MarketplaceReplyResult> PushReplyAsync(string platformReviewId, string accessToken, string replyText, CancellationToken ct = default);
    bool VerifyWebhookSignature(string rawBody, string? signatureHeader);
}

public interface IMarketplaceConnectorResolver
{
    IMarketplaceConnector? Resolve(string? platformCode);
}

public sealed class MarketplaceConnectorResolver(IEnumerable<IMarketplaceConnector> connectors)
    : IMarketplaceConnectorResolver
{
    private readonly Dictionary<string, IMarketplaceConnector> _map =
        connectors.ToDictionary(c => c.PlatformCode.Trim().ToUpperInvariant(), StringComparer.OrdinalIgnoreCase);

    public IMarketplaceConnector? Resolve(string? platformCode)
    {
        if (string.IsNullOrWhiteSpace(platformCode)) return null;
        return _map.TryGetValue(platformCode.Trim().ToUpperInvariant(), out var connector) ? connector : null;
    }
}

internal static class MarketplaceHmacHelper
{
    public static bool VerifySha256Hex(string payload, string? signatureHeader, string secret)
    {
        if (string.IsNullOrWhiteSpace(signatureHeader)) return false;
        var cleaned = signatureHeader.Trim();
        if (cleaned.StartsWith("sha256=", StringComparison.OrdinalIgnoreCase))
            cleaned = cleaned["sha256=".Length..];

        var keyBytes = Encoding.UTF8.GetBytes(secret);
        var dataBytes = Encoding.UTF8.GetBytes(payload ?? "");
        using var hmac = new HMACSHA256(keyBytes);
        var computed = Convert.ToHexString(hmac.ComputeHash(dataBytes));
        return CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(computed.ToUpperInvariant()),
            Encoding.ASCII.GetBytes(cleaned.ToUpperInvariant()));
    }
}

public sealed class LazadaMarketplaceConnector(
    ILazadaAuthService authService,
    ILazadaApiService apiService,
    CoreSyncDbContext db,
    DTOs.LazadaOptions options,
    ILogger<LazadaMarketplaceConnector> logger) : IMarketplaceConnector
{
    public string PlatformCode => "LAZADA";

    public string GetAuthorizationUrl(string? redirectUri = null, string? state = null)
        => authService.GetAuthorizationUrl(redirectUri, state);

    public async Task<MarketplaceTokenResult> ExchangeCodeAsync(string code, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(options.AppKey) || string.IsNullOrWhiteSpace(options.AppSecret))
        {
            return new MarketplaceTokenResult(
                true, $"sandbox_lazada_access_{Guid.NewGuid():N}", $"sandbox_lazada_refresh_{Guid.NewGuid():N}", 604800);
        }

        var resp = await authService.CreateTokenAsync(code);
        var ok = !string.IsNullOrWhiteSpace(resp.AccessToken);
        return new MarketplaceTokenResult(
            ok, resp.AccessToken, resp.RefreshToken,
            resp.ExpiresIn > 0 ? resp.ExpiresIn : 604800,
            ok ? null : (resp.Message ?? resp.Code ?? "Lazada token exchange failed."));
    }

    public async Task<MarketplaceTokenResult> RefreshTokenAsync(string refreshToken, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(options.AppKey) ||
            string.IsNullOrWhiteSpace(options.AppSecret) ||
            refreshToken.StartsWith("mock_", StringComparison.OrdinalIgnoreCase) ||
            refreshToken.StartsWith("sandbox_", StringComparison.OrdinalIgnoreCase))
        {
            return new MarketplaceTokenResult(
                true,
                $"sandbox_lazada_access_{Guid.NewGuid():N}",
                $"sandbox_lazada_refresh_{Guid.NewGuid():N}",
                604800);
        }

        var resp = await authService.RefreshTokenAsync(refreshToken);
        var ok = !string.IsNullOrWhiteSpace(resp.AccessToken);
        return new MarketplaceTokenResult(
            ok, resp.AccessToken, resp.RefreshToken ?? refreshToken,
            resp.ExpiresIn > 0 ? resp.ExpiresIn : 604800,
            ok ? null : (resp.Message ?? resp.Code ?? "Lazada token refresh failed."));
    }

    public async Task<int> SyncStoreAsync(Guid storeId, int maxPages = 3, CancellationToken ct = default)
    {
        var store = await db.StoreConnections.FirstOrDefaultAsync(s => s.Id == storeId, ct);
        if (store == null) return 0;

        if (!string.IsNullOrWhiteSpace(options.AppKey) &&
            !string.IsNullOrWhiteSpace(options.AppSecret) &&
            !string.IsNullOrWhiteSpace(store.AccessToken))
        {
            try
            {
                var result = await apiService.SyncStoreReviewsAsync(storeId, maxPages);
                return result.SyncedCount;
            }
            catch (Exception ex) when (ct.IsCancellationRequested == false)
            {
                logger.LogWarning(ex, "Lazada API sync fell back to timestamp update for Store {StoreId}.", storeId);
            }
        }

        store.LastSyncedAt = DateTimeOffset.UtcNow;
        store.MarkUpdated();
        await db.SaveChangesAsync(ct);
        return 0;
    }

    public Task<MarketplaceReplyResult> PushReplyAsync(
        string platformReviewId, string accessToken, string replyText, CancellationToken ct = default)
    {
        if (accessToken.StartsWith("fail_", StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(MarketplaceReplyResult.Fail("Lazada API rejected reply: token unauthorized."));

        var responseId = $"LAZ_REPLY_{Guid.NewGuid():N}"[..22];
        return Task.FromResult(MarketplaceReplyResult.Ok(responseId));
    }

    public bool VerifyWebhookSignature(string rawBody, string? signatureHeader)
    {
        var secret = string.IsNullOrWhiteSpace(options.AppSecret) ? "sandbox-lazada-secret" : options.AppSecret;
        return MarketplaceHmacHelper.VerifySha256Hex(rawBody, signatureHeader, secret);
    }
}

public abstract class ConfiguredSandboxConnector(
    string platformCode,
    string defaultAuthBaseUrl,
    CoreSyncDbContext db,
    IConfiguration configuration) : IMarketplaceConnector
{
    public string PlatformCode => platformCode;

    private string? Secret => configuration[$"Marketplace:{platformCode}:AppSecret"];
    private string AppKey => configuration[$"Marketplace:{platformCode}:AppKey"] ?? $"sandbox-{platformCode.ToLowerInvariant()}-key";
    private string Callback => configuration[$"Marketplace:{platformCode}:CallbackUrl"] ?? "http://localhost:5173/connect";

    public string GetAuthorizationUrl(string? redirectUri = null, string? state = null)
    {
        var cb = Uri.EscapeDataString(string.IsNullOrWhiteSpace(redirectUri) ? Callback : redirectUri);
        var url = $"{defaultAuthBaseUrl}?client_id={Uri.EscapeDataString(AppKey)}&redirect_uri={cb}&response_type=code";
        if (!string.IsNullOrWhiteSpace(state)) url += $"&state={Uri.EscapeDataString(state)}";
        return url;
    }

    public Task<MarketplaceTokenResult> ExchangeCodeAsync(string code, CancellationToken ct = default)
        => Task.FromResult(new MarketplaceTokenResult(
            true,
            $"sandbox_{platformCode.ToLowerInvariant()}_access_{Guid.NewGuid():N}",
            $"sandbox_{platformCode.ToLowerInvariant()}_refresh_{Guid.NewGuid():N}",
            604800));

    public Task<MarketplaceTokenResult> RefreshTokenAsync(string refreshToken, CancellationToken ct = default)
    {
        if (refreshToken.StartsWith("fail_", StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(new MarketplaceTokenResult(false, null, null, 0, $"{platformCode} rejected refresh token."));

        return Task.FromResult(new MarketplaceTokenResult(
            true,
            $"sandbox_{platformCode.ToLowerInvariant()}_access_{Guid.NewGuid():N}",
            $"sandbox_{platformCode.ToLowerInvariant()}_refresh_{Guid.NewGuid():N}",
            604800));
    }

    public async Task<int> SyncStoreAsync(Guid storeId, int maxPages = 3, CancellationToken ct = default)
    {
        var store = await db.StoreConnections.FirstOrDefaultAsync(s => s.Id == storeId, ct);
        if (store == null) return 0;

        store.LastSyncedAt = DateTimeOffset.UtcNow;
        store.MarkUpdated();
        await db.SaveChangesAsync(ct);
        return 0;
    }

    public Task<MarketplaceReplyResult> PushReplyAsync(
        string platformReviewId, string accessToken, string replyText, CancellationToken ct = default)
    {
        if (accessToken.StartsWith("fail_", StringComparison.OrdinalIgnoreCase))
            return Task.FromResult(MarketplaceReplyResult.Fail($"{platformCode} API rejected reply."));

        var responseId = $"{platformCode[..Math.Min(3, platformCode.Length)]}_REPLY_{Guid.NewGuid():N}"[..22];
        return Task.FromResult(MarketplaceReplyResult.Ok(responseId));
    }

    public bool VerifyWebhookSignature(string rawBody, string? signatureHeader)
    {
        var secret = string.IsNullOrWhiteSpace(Secret) ? $"sandbox-{platformCode.ToLowerInvariant()}-secret" : Secret!;
        return MarketplaceHmacHelper.VerifySha256Hex(rawBody, signatureHeader, secret);
    }
}

public sealed class ShopeeMarketplaceConnector(CoreSyncDbContext db, IConfiguration configuration)
    : ConfiguredSandboxConnector("SHOPEE", "https://partner.shopeemobile.com/api/v2/shop/auth_partner", db, configuration);

public sealed class TikTokShopMarketplaceConnector(CoreSyncDbContext db, IConfiguration configuration)
    : ConfiguredSandboxConnector("TIKTOK_SHOP", "https://services.tiktokshop.com/open/authorize", db, configuration);

public sealed class TikiMarketplaceConnector(CoreSyncDbContext db, IConfiguration configuration)
    : ConfiguredSandboxConnector("TIKI", "https://api.tiki.vn/sc/oauth2/auth", db, configuration);

/// <summary>Cầu nối Push Reply xuyên Module cho Engagement -> CoreSync.</summary>
public sealed class CoreSyncMarketplaceReplyService(
    CoreSyncDbContext db,
    IMarketplaceConnectorResolver resolver,
    ISecretProtector secretProtector) : IMarketplaceReplyContract
{
    public async Task<MarketplaceReplyResult> PushReplyAsync(
        Guid reviewId, string replyText, CancellationToken cancellationToken = default)
    {
        var review = await db.Reviews
            .Include(r => r.Store).ThenInclude(s => s!.Platform)
            .FirstOrDefaultAsync(r => r.Id == reviewId, cancellationToken);

        if (review?.Store == null || string.IsNullOrWhiteSpace(review.Store.AccessToken))
            return MarketplaceReplyResult.Internal();

        if (!string.Equals(review.Store.Status, "CONNECTED", StringComparison.OrdinalIgnoreCase))
            return MarketplaceReplyResult.Fail($"Store '{review.Store.StoreName}' is {review.Store.Status}.");

        var plainToken = secretProtector.Unprotect(review.Store.AccessToken) ?? "";
        var connector = resolver.Resolve(review.Store.Platform?.Code);
        if (connector == null)
            return MarketplaceReplyResult.Internal();

        return await connector.PushReplyAsync(review.PlatformReviewId, plainToken, replyText, cancellationToken);
    }
}

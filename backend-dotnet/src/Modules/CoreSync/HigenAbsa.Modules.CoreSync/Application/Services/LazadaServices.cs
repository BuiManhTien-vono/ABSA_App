using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using HigenAbsa.Modules.CoreSync.Application.DTOs;
using HigenAbsa.Modules.CoreSync.Domain;
using HigenAbsa.Modules.CoreSync.Infrastructure;
using HigenAbsa.SharedKernel.Contracts;
using HigenAbsa.SharedKernel.Events;
using HigenAbsa.SharedKernel.Security;

namespace HigenAbsa.Modules.CoreSync.Application.Services;

public interface ILazadaSignatureService
{
    string GenerateSign(string apiPath, IDictionary<string, string> parameters, string appSecret);
}

public class LazadaSignatureService : ILazadaSignatureService
{
    public string GenerateSign(string apiPath, IDictionary<string, string> parameters, string appSecret)
    {
        ArgumentNullException.ThrowIfNull(parameters);
        ArgumentException.ThrowIfNullOrWhiteSpace(appSecret);

        var sortedParams = parameters
            .Where(kvp => kvp.Key != "sign" && !string.IsNullOrEmpty(kvp.Value))
            .OrderBy(kvp => kvp.Key, StringComparer.Ordinal)
            .ToList();

        var sb = new StringBuilder();
        if (!string.IsNullOrEmpty(apiPath))
        {
            sb.Append(apiPath);
        }

        foreach (var (key, val) in sortedParams)
        {
            sb.Append(key).Append(val);
        }

        byte[] keyBytes = Encoding.UTF8.GetBytes(appSecret);
        byte[] inputBytes = Encoding.UTF8.GetBytes(sb.ToString());

        using var hmac = new HMACSHA256(keyBytes);
        byte[] hashBytes = hmac.ComputeHash(inputBytes);

        return Convert.ToHexString(hashBytes);
    }
}

public interface ILazadaAuthService
{
    string GetAuthorizationUrl(string? redirectUri = null, string? state = null);
    Task<LazadaTokenResponse> CreateTokenAsync(string code);
    Task<LazadaTokenResponse> RefreshTokenAsync(string refreshToken);
}

public class LazadaAuthService(
    HttpClient httpClient,
    LazadaOptions options,
    ILazadaSignatureService signatureService,
    ILogger<LazadaAuthService> logger) : ILazadaAuthService
{
    public string GetAuthorizationUrl(string? redirectUri = null, string? state = null)
    {
        var callback = !string.IsNullOrWhiteSpace(redirectUri) ? redirectUri : options.CallbackUrl;

        var url = "https://auth.lazada.com/oauth/authorize" +
                  "?response_type=code" +
                  "&force_auth=true" +
                  "&redirect_uri=" + Uri.EscapeDataString(callback) +
                  "&client_id=" + Uri.EscapeDataString(options.AppKey);

        if (!string.IsNullOrWhiteSpace(state))
        {
            url += "&state=" + Uri.EscapeDataString(state);
        }

        return url;
    }

    public async Task<LazadaTokenResponse> CreateTokenAsync(string code)
    {
        const string apiPath = "/auth/token/create";
        string timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();

        var parameters = new Dictionary<string, string>
        {
            { "app_key", options.AppKey },
            { "code", code },
            { "timestamp", timestamp },
            { "sign_method", "sha256" }
        };

        string sign = signatureService.GenerateSign(apiPath, parameters, options.AppSecret);
        parameters.Add("sign", sign);

        string requestUrl = $"{options.AuthBaseUrl.TrimEnd('/')}{apiPath}";
        logger.LogInformation("Requesting Lazada OAuth access token via {Path}", apiPath);
        using var content = new FormUrlEncodedContent(parameters);
        var response = await httpClient.PostAsync(requestUrl, content);
        string responseString = await response.Content.ReadAsStringAsync();

        var tokenResponse = JsonSerializer.Deserialize<LazadaTokenResponse>(responseString, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });

        return tokenResponse ?? new LazadaTokenResponse
        {
            Code = "ERROR",
            Message = "Failed to parse token response from Lazada."
        };
    }

    public async Task<LazadaTokenResponse> RefreshTokenAsync(string refreshToken)
    {
        const string apiPath = "/auth/token/refresh";
        string timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();

        var parameters = new Dictionary<string, string>
        {
            { "app_key", options.AppKey },
            { "refresh_token", refreshToken },
            { "timestamp", timestamp },
            { "sign_method", "sha256" }
        };

        string sign = signatureService.GenerateSign(apiPath, parameters, options.AppSecret);
        parameters.Add("sign", sign);

        string requestUrl = $"{options.AuthBaseUrl.TrimEnd('/')}{apiPath}";
        logger.LogInformation("Requesting Lazada OAuth access token via {Path}", apiPath);
        using var content = new FormUrlEncodedContent(parameters);
        var response = await httpClient.PostAsync(requestUrl, content);
        string responseString = await response.Content.ReadAsStringAsync();

        var tokenResponse = JsonSerializer.Deserialize<LazadaTokenResponse>(responseString, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });

        return tokenResponse ?? new LazadaTokenResponse
        {
            Code = "ERROR",
            Message = "Failed to parse refresh token response from Lazada."
        };
    }
}

public interface ILazadaApiService
{
    Task<LazadaReviewListResponse> GetProductReviewListAsync(
        string accessToken,
        long? itemId = null,
        int pageNo = 1,
        int pageSize = 20);

    Task<LazadaSyncResultDto> SyncStoreReviewsAsync(Guid storeId, int maxPages = 3);
}

public class LazadaApiService(
    HttpClient httpClient,
    LazadaOptions options,
    ILazadaSignatureService signatureService,
    CoreSyncDbContext db,
    IInMemoryEventBus eventBus,
    IInferenceLookupContract inferenceLookup,
    ILogger<LazadaApiService> logger,
    ISecretProtector? secretProtector = null,
    IOutboxTransactionRunner? outboxTx = null) : ILazadaApiService
{
    private readonly ISecretProtector _secretProtector = secretProtector ?? PassThroughSecretProtector.Instance;
    public async Task<LazadaReviewListResponse> GetProductReviewListAsync(
        string accessToken,
        long? itemId = null,
        int pageNo = 1,
        int pageSize = 20)
    {
        const string apiPath = "/review/seller/list";
        string timestamp = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds().ToString();

        var parameters = new Dictionary<string, string>
        {
            { "app_key", options.AppKey },
            { "access_token", accessToken },
            { "timestamp", timestamp },
            { "sign_method", "sha256" },
            { "page_no", pageNo.ToString() },
            { "page_size", pageSize.ToString() }
        };

        if (itemId.HasValue && itemId.Value > 0)
        {
            parameters.Add("item_id", itemId.Value.ToString());
        }

        string sign = signatureService.GenerateSign(apiPath, parameters, options.AppSecret);
        parameters.Add("sign", sign);

        string queryString = string.Join("&", parameters.Select(kvp => $"{Uri.EscapeDataString(kvp.Key)}={Uri.EscapeDataString(kvp.Value)}"));
        string requestUrl = $"{options.ApiBaseUrl.TrimEnd('/')}{apiPath}?{queryString}";

        var response = await httpClient.GetAsync(requestUrl);
        string responseString = await response.Content.ReadAsStringAsync();

        var reviewResponse = JsonSerializer.Deserialize<LazadaReviewListResponse>(responseString, new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        });

        return reviewResponse ?? new LazadaReviewListResponse
        {
            Code = "ERROR",
            Message = "Failed to deserialize review list from Lazada."
        };
    }

    private static string? BuyerKey(string? buyerName)
    {
        if (string.IsNullOrWhiteSpace(buyerName)) return null;
        var key = buyerName.Trim();
        return key.Length > 100 ? key[..100] : key;
    }

    public async Task<LazadaSyncResultDto> SyncStoreReviewsAsync(Guid storeId, int maxPages = 3)
    {
        var store = await db.StoreConnections.FindAsync(storeId);
        if (store == null)
            throw new InvalidOperationException($"Store with ID '{storeId}' was not found.");

        if (string.IsNullOrWhiteSpace(store.AccessToken))
            throw new InvalidOperationException($"Store '{store.StoreName}' does not have an active Access Token.");

        var plainAccessToken = _secretProtector.Unprotect(store.AccessToken)
            ?? throw new InvalidOperationException($"Store '{store.StoreName}' Access Token could not be decrypted.");

        logger.LogInformation("Starting Lazada review sync for store {StoreId} ({StoreName}), maxPages={MaxPages}",
            store.Id, store.StoreName, maxPages);

        int syncedCount = 0;
        int skippedCount = 0;
        var savedReviews = new List<ReviewListDto>();

        for (int page = 1; page <= maxPages; page++)
        {
            var lazadaResult = await GetProductReviewListAsync(plainAccessToken, pageNo: page, pageSize: 20);
            if (lazadaResult.Code != "0" || lazadaResult.Data?.Items == null || lazadaResult.Data.Items.Count == 0)
                break;

            var items = lazadaResult.Data.Items;

            // P1-BE-03: kiểm tra trùng theo lô (1 câu truy vấn) thay vì AnyAsync từng dòng.
            var batchReviewIds = items.Select(i => $"LAZADA_{i.Id}").Distinct().ToList();
            var existingReviewIds = (await db.Reviews
                    .Where(r => batchReviewIds.Contains(r.PlatformReviewId))
                    .Select(r => r.PlatformReviewId)
                    .ToListAsync())
                .ToHashSet(StringComparer.Ordinal);

            var newItems = new List<LazadaReviewItem>();
            foreach (var item in items)
            {
                string platformReviewId = $"LAZADA_{item.Id}";
                if (!existingReviewIds.Add(platformReviewId))
                {
                    skippedCount++;
                    continue;
                }
                newItems.Add(item);
            }
            if (newItems.Count == 0) continue;

            // REQ-REM-03: upsert Product & Customer để Review luôn có ProductId / CustomerId.
            var platformProductIds = newItems.Where(i => i.ItemId > 0).Select(i => i.ItemId.ToString()).Distinct().ToList();
            var productsByPlatformId = (await db.Products
                    .Where(p => p.StoreId == store.Id && platformProductIds.Contains(p.PlatformProductId))
                    .ToListAsync())
                .ToDictionary(p => p.PlatformProductId, StringComparer.Ordinal);

            var buyerKeys = newItems
                .Select(i => BuyerKey(i.BuyerName))
                .Where(k => k != null).Select(k => k!).Distinct().ToList();
            var customersByKey = (await db.Customers
                    .Where(c => c.StoreId == store.Id && buyerKeys.Contains(c.PlatformUserId))
                    .ToListAsync())
                .ToDictionary(c => c.PlatformUserId, StringComparer.Ordinal);

            var pageReviews = new List<Review>(newItems.Count);
            foreach (var item in newItems)
            {
                Product? product = null;
                if (item.ItemId > 0)
                {
                    var pid = item.ItemId.ToString();
                    if (!productsByPlatformId.TryGetValue(pid, out product))
                    {
                        product = new Product
                        {
                            StoreId = store.Id,
                            PlatformProductId = pid,
                            Name = $"Sản phẩm Lazada #{pid}"
                        };
                        db.Products.Add(product);
                        productsByPlatformId[pid] = product;
                    }
                }

                Customer? customer = null;
                var key = BuyerKey(item.BuyerName);
                if (key != null && !customersByKey.TryGetValue(key, out customer))
                {
                    customer = new Customer
                    {
                        StoreId = store.Id,
                        PlatformUserId = key,
                        DisplayName = item.BuyerName?.Trim(),
                        TotalReviewsCount = 0
                    };
                    db.Customers.Add(customer);
                    customersByKey[key] = customer;
                }

                var review = new Review
                {
                    StoreId = store.Id,
                    ProductId = product?.Id,
                    CustomerId = customer?.Id,
                    PlatformReviewId = $"LAZADA_{item.Id}",
                    Rating = (byte)Math.Clamp(item.Rating, 1, 5),
                    CommentText = item.ReviewContent ?? "",
                    ReviewCreatedAt = DateTimeOffset.FromUnixTimeMilliseconds(item.CreateTime),
                    SyncedAt = DateTimeOffset.UtcNow,
                    Status = "PENDING"
                };
                pageReviews.Add(review);
                db.Reviews.Add(review);
            }

            async Task PersistPageAsync(CancellationToken ct)
            {
                await db.SaveChangesAsync(ct);

                var pageEvents = pageReviews.Select(review =>
                    new ReviewCreatedIntegrationEvent(
                        review.Id, store.Id, review.Rating, review.CommentText ?? "", review.ReviewCreatedAt)
                    {
                        StoreName = store.StoreName
                    }).ToList();
                await eventBus.PublishManyAsync(pageEvents, ct);
            }

            if (outboxTx != null)
                await outboxTx.ExecuteAsync(db, PersistPageAsync);
            else
                await PersistPageAsync(CancellationToken.None);

            await CustomerRiskEvaluator.RefreshAsync(db,
                pageReviews.Where(r => r.CustomerId.HasValue).Select(r => r.CustomerId!.Value).Distinct().ToList());

            var analysesById = await inferenceLookup.GetAnalysesByReviewIdsAsync(pageReviews.Select(r => r.Id));

            foreach (var review in pageReviews)
            {
                analysesById.TryGetValue(review.Id, out var analysis);

                savedReviews.Add(new ReviewListDto
                {
                    Id = review.Id,
                    PlatformReviewId = review.PlatformReviewId,
                    Rating = review.Rating,
                    CommentText = review.CommentText,
                    Status = review.Status,
                    ReviewCreatedAt = review.ReviewCreatedAt,
                    StoreName = store.StoreName,
                    ProductName = review.Product?.Name,
                    OverallSentiment = analysis?.OverallSentiment,
                    SentimentScore = analysis?.Confidence
                });

                syncedCount++;
            }
        }

        store.LastSyncedAt = DateTimeOffset.UtcNow;
        store.MarkUpdated();
        await db.SaveChangesAsync();

        return new LazadaSyncResultDto
        {
            StoreId = store.Id,
            StoreName = store.StoreName,
            SyncedCount = syncedCount,
            SkippedCount = skippedCount,
            SyncedReviews = savedReviews
        };
    }
}


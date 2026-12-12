using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using HigenAbsa.Modules.CoreSync.Application.DTOs;
using HigenAbsa.Modules.CoreSync.Application.Services;
using HigenAbsa.Modules.CoreSync.Infrastructure;
using HigenAbsa.SharedKernel.Security;
using Microsoft.EntityFrameworkCore;

namespace HigenAbsa.Modules.CoreSync.Endpoints;

[ApiController]
[Route("api/v1/lazada")]
public class LazadaController(
    ILazadaAuthService authService,
    ILazadaApiService apiService,
    ILogger<LazadaController> logger,
    CoreSyncDbContext? db = null,
    ISecretProtector? secretProtector = null,
    IMarketplaceConnectorResolver? connectorResolver = null) : ControllerBase
{
    [HttpGet("authorize-url")]
    [Authorize]
    [ProducesResponseType(typeof(object), StatusCodes.Status200OK)]
    public IActionResult GetAuthorizeUrl([FromQuery] string? redirectUri, [FromQuery] string? state)
    {
        var url = authService.GetAuthorizationUrl(redirectUri, state);
        return Ok(new { url });
    }

    [HttpPost("token")]
    [Authorize]
    [ProducesResponseType(typeof(LazadaTokenResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> CreateToken([FromBody] LazadaTokenRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.Code))
            return BadRequest(new { detail = "Authorization code is required." });

        var tokenResponse = await authService.CreateTokenAsync(request.Code);
        if (tokenResponse.Code != "0" && !string.IsNullOrEmpty(tokenResponse.Code))
            return BadRequest(tokenResponse);

        return Ok(tokenResponse);
    }

    [HttpPost("sync/{storeId:guid}")]
    [Authorize]
    [ProducesResponseType(typeof(LazadaSyncResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> SyncStoreReviews(Guid storeId, [FromQuery] int maxPages = 3)
    {
        try
        {
            var result = await apiService.SyncStoreReviewsAsync(storeId, maxPages);
            return Ok(result);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { detail = ex.Message });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to sync Lazada store reviews for StoreId: {StoreId}", storeId);
            return StatusCode(500, new { detail = "Lazada API sync failed." });
        }
    }

    [HttpPost("refresh-token/{storeId:guid}")]
    [Authorize]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RefreshStoreToken(Guid storeId, CancellationToken ct = default)
    {
        if (db == null)
            return StatusCode(500, new { detail = "Store database context is unavailable." });

        var store = await db.StoreConnections
            .Include(s => s.Platform)
            .FirstOrDefaultAsync(s => s.Id == storeId, ct);
        if (store == null)
            return NotFound(new { detail = $"Store '{storeId}' not found." });

        if (string.IsNullOrWhiteSpace(store.RefreshToken))
            return BadRequest(new { detail = "Store does not have a RefreshToken to renew." });

        var protector = secretProtector ?? PassThroughSecretProtector.Instance;
        var plainRefresh = protector.Unprotect(store.RefreshToken);
        if (string.IsNullOrWhiteSpace(plainRefresh))
            return BadRequest(new { detail = "Unable to decrypt stored RefreshToken." });

        MarketplaceTokenResult result;
        var connector = connectorResolver?.Resolve(store.Platform?.Code ?? "LAZADA");
        if (connector != null)
        {
            result = await connector.RefreshTokenAsync(plainRefresh, ct);
        }
        else
        {
            var raw = await authService.RefreshTokenAsync(plainRefresh);
            result = new MarketplaceTokenResult(
                !string.IsNullOrWhiteSpace(raw.AccessToken),
                raw.AccessToken,
                raw.RefreshToken ?? plainRefresh,
                raw.ExpiresIn > 0 ? raw.ExpiresIn : 604800,
                raw.Message);
        }

        if (!result.Success || string.IsNullOrWhiteSpace(result.AccessToken))
            return BadRequest(new { detail = result.ErrorMessage ?? "OAuth token refresh failed." });

        store.AccessToken = protector.Protect(result.AccessToken);
        if (!string.IsNullOrWhiteSpace(result.RefreshToken))
            store.RefreshToken = protector.Protect(result.RefreshToken);
        store.TokenExpiresAt = DateTimeOffset.UtcNow.AddSeconds(
            result.ExpiresInSeconds > 0 ? result.ExpiresInSeconds : 604800);
        store.Status = "CONNECTED";
        store.MarkUpdated();
        await db.SaveChangesAsync(ct);

        return Ok(new
        {
            store_id = store.Id,
            status = store.Status,
            token_expires_at = store.TokenExpiresAt
        });
    }
}


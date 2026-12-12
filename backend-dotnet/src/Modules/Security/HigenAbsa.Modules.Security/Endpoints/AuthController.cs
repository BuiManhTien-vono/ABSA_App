using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using HigenAbsa.Modules.Security.Application.DTOs;
using HigenAbsa.Modules.Security.Application.Services;

namespace HigenAbsa.Modules.Security.Endpoints;

[ApiController]
[Route("api/v1/auth")]
public class AuthController(
    IAuthService authService,
    ILogger<AuthController> logger,
    IHostEnvironment? environment = null) : ControllerBase
{
    public const string RefreshTokenCookieName = "absa_refresh_token";
    public const string RefreshTokenCookiePath = "/api/v1/auth";

    [HttpPost("register")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request)
    {
        try
        {
            string ipAddress = GetClientIpAddress();
            var result = await authService.RegisterAsync(request, ipAddress);
            AppendRefreshTokenCookie(result.RefreshToken);
            logger.LogInformation("User registered successfully: {Email}", request.Email);
            return Ok(SanitizeForEnvironment(result));
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { detail = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { detail = ex.Message });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Registration failed for {Email}", request.Email);
            return StatusCode(500, new { detail = "An error occurred during registration." });
        }
    }

    [HttpPost("login")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request)
    {
        try
        {
            string ipAddress = GetClientIpAddress();
            var result = await authService.LoginAsync(request, ipAddress);
            AppendRefreshTokenCookie(result.RefreshToken);
            logger.LogInformation("User logged in: {Email}", request.Email);
            return Ok(SanitizeForEnvironment(result));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { detail = ex.Message });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Login failed for {Email}", request.Email);
            return StatusCode(500, new { detail = "An error occurred during login." });
        }
    }

    [HttpPost("refresh-token")]
    [EnableRateLimiting("auth")]
    [ProducesResponseType(typeof(AuthResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> RefreshToken([FromBody] RefreshTokenRequest? request = null)
    {
        try
        {
            var token = Request.Cookies.TryGetValue(RefreshTokenCookieName, out var cookieToken) && !string.IsNullOrWhiteSpace(cookieToken)
                ? cookieToken
                : request?.RefreshToken;

            if (string.IsNullOrWhiteSpace(token))
                return Unauthorized(new { detail = "Refresh token is missing." });

            string ipAddress = GetClientIpAddress();
            var result = await authService.RefreshTokenAsync(token, ipAddress);
            AppendRefreshTokenCookie(result.RefreshToken);
            return Ok(SanitizeForEnvironment(result));
        }
        catch (UnauthorizedAccessException ex)
        {
            return Unauthorized(new { detail = ex.Message });
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Token refresh failed");
            return StatusCode(500, new { detail = "An error occurred during token refresh." });
        }
    }

    [Authorize]
    [HttpPost("logout")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    public async Task<IActionResult> Logout([FromBody] RefreshTokenRequest? request = null)
    {
        string ipAddress = GetClientIpAddress();
        var token = Request.Cookies.TryGetValue(RefreshTokenCookieName, out var cookieToken) && !string.IsNullOrWhiteSpace(cookieToken)
            ? cookieToken
            : request?.RefreshToken;

        if (!string.IsNullOrWhiteSpace(token))
        {
            await authService.LogoutAsync(token, ipAddress);
        }
        else if (Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            await authService.LogoutByUserIdAsync(userId, ipAddress);
        }

        Response.Cookies.Delete(RefreshTokenCookieName, BuildRefreshCookieOptions());
        return Ok(new { message = "Logged out successfully." });
    }

    [Authorize]
    [HttpGet("me")]
    [ProducesResponseType(typeof(UserProfileDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetProfile()
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userIdClaim == null || !Guid.TryParse(userIdClaim, out var userId))
            return Unauthorized(new { detail = "Invalid user claim." });

        var profile = await authService.GetProfileAsync(userId);
        if (profile == null) return Unauthorized(new { detail = "User not found." });
        if (!profile.IsActive) return Unauthorized(new { detail = "Account disabled." });

        return Ok(profile);
    }

    [Authorize]
    [HttpPut("change-password")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> ChangePassword([FromBody] ChangePasswordRequest request)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userIdClaim == null || !Guid.TryParse(userIdClaim, out var userId))
            return Unauthorized(new { detail = "Invalid user claim." });

        try
        {
            await authService.ChangePasswordAsync(userId, request.CurrentPassword, request.NewPassword);
            return Ok(new { message = "Password changed successfully." });
        }
        catch (UnauthorizedAccessException ex)
        {
            return BadRequest(new { detail = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new { detail = ex.Message });
        }
    }

    [Authorize]
    [HttpGet("sessions")]
    [ProducesResponseType(typeof(List<ActiveSessionDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetActiveSessions()
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userIdClaim == null || !Guid.TryParse(userIdClaim, out var userId))
            return Unauthorized(new { detail = "Invalid user claim." });

        Request.Cookies.TryGetValue(RefreshTokenCookieName, out var currentCookie);
        var sessions = await authService.GetActiveSessionsAsync(userId, currentCookie);
        return Ok(sessions);
    }

    [Authorize]
    [HttpDelete("sessions/{sessionId:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RevokeSession(Guid sessionId)
    {
        var userIdClaim = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (userIdClaim == null || !Guid.TryParse(userIdClaim, out var userId))
            return Unauthorized(new { detail = "Invalid user claim." });

        var revoked = await authService.RevokeSessionAsync(userId, sessionId, GetClientIpAddress());
        if (!revoked)
            return NotFound(new { detail = "Active session not found." });

        return Ok(new { revoked = true, session_id = sessionId });
    }

    private CookieOptions BuildRefreshCookieOptions(DateTimeOffset? expires = null) => new()
    {
        HttpOnly = true,
        Secure = (environment?.IsProduction() == true) || Request.IsHttps,
        SameSite = SameSiteMode.Strict,
        Path = RefreshTokenCookiePath,
        Expires = expires
    };

    private void AppendRefreshTokenCookie(string refreshToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken)) return;
        Response.Cookies.Append(
            RefreshTokenCookieName,
            refreshToken,
            BuildRefreshCookieOptions(DateTimeOffset.UtcNow.AddDays(7)));
    }

    private AuthResponse SanitizeForEnvironment(AuthResponse response)
    {
        if (environment?.IsProduction() != true)
            return response;

        // P2-OPS-01: Trên Production không trả refresh_token thô trong JSON body để chặn đánh cắp qua XSS
        return new AuthResponse
        {
            AccessToken = response.AccessToken,
            RefreshToken = "",
            TokenType = response.TokenType,
            ExpiresInSeconds = response.ExpiresInSeconds,
            User = response.User
        };
    }

    private string GetClientIpAddress()
    {
        if (Request.Headers.TryGetValue("X-Forwarded-For", out var forwardedFor))
            return forwardedFor.FirstOrDefault() ?? "127.0.0.1";

        return HttpContext.Connection.RemoteIpAddress?.ToString() ?? "127.0.0.1";
    }
}

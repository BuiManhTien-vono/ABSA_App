using System.ComponentModel.DataAnnotations;

namespace HigenAbsa.Modules.Security.Application.DTOs;

public class RegisterRequest
{
    [Required, EmailAddress]
    public string Email { get; set; } = "";

    [Required, MinLength(6, ErrorMessage = "Password must be at least 6 characters long")]
    public string Password { get; set; } = "";

    [Required, MinLength(2)]
    public string FullName { get; set; } = "";

    public string? PhoneNumber { get; set; }

    public string Role { get; set; } = "STORE_MANAGER";
}

public class LoginRequest
{
    [Required, EmailAddress]
    public string Email { get; set; } = "";

    [Required]
    public string Password { get; set; } = "";
}

public class RefreshTokenRequest
{
    public string? RefreshToken { get; set; }
}

public class AuthResponse
{
    public string AccessToken { get; set; } = "";
    public string RefreshToken { get; set; } = "";
    public string TokenType { get; set; } = "Bearer";
    public int ExpiresInSeconds { get; set; } = 3600;
    public UserProfileDto User { get; set; } = new();
}

public class UserProfileDto
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Email { get; set; } = "";
    public string FullName { get; set; } = "";
    public string? PhoneNumber { get; set; }
    public string Role { get; set; } = "";
    public bool IsActive { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class UserListDto
{
    public Guid Id { get; set; }
    public Guid TenantId { get; set; }
    public string Email { get; set; } = "";
    public string FullName { get; set; } = "";
    public string? PhoneNumber { get; set; }
    public string Role { get; set; } = "";
    public bool IsActive { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class CreateUserRequest
{
    [Required, EmailAddress]
    public string Email { get; set; } = "";

    [Required, MinLength(6, ErrorMessage = "Password must be at least 6 characters long")]
    public string Password { get; set; } = "";

    [Required, MinLength(2)]
    public string FullName { get; set; } = "";

    public string? PhoneNumber { get; set; }

    [Required, RegularExpression("^(SUPER_ADMIN|ADMIN|STORE_MANAGER|CSKH_STAFF)$",
        ErrorMessage = "Role must be SUPER_ADMIN, ADMIN, STORE_MANAGER, or CSKH_STAFF")]
    public string Role { get; set; } = "STORE_MANAGER";

    public Guid? TenantId { get; set; }
}

public class UpdateUserRequest
{
    [MinLength(2)]
    public string? FullName { get; set; }

    public string? PhoneNumber { get; set; }

    [RegularExpression("^(SUPER_ADMIN|ADMIN|STORE_MANAGER|CSKH_STAFF)$",
        ErrorMessage = "Role must be SUPER_ADMIN, ADMIN, STORE_MANAGER, or CSKH_STAFF")]
    public string? Role { get; set; }

    public bool? IsActive { get; set; }
}

public class ChangePasswordRequest
{
    [Required]
    public string CurrentPassword { get; set; } = "";

    [Required, MinLength(6, ErrorMessage = "New password must be at least 6 characters long")]
    public string NewPassword { get; set; } = "";
}

public class TenantDto
{
    public Guid Id { get; set; }
    public string Name { get; set; } = "";
    public string PlanTier { get; set; } = "PRO";
    public bool IsActive { get; set; }
    public int QuotaPerMonth { get; set; }
    public int UsedQuotaThisMonth { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}

public class CreateTenantRequest
{
    [Required, MaxLength(200)]
    public string Name { get; set; } = "";

    [MaxLength(50)]
    public string PlanTier { get; set; } = "PRO";

    [Range(1, 100_000_000)]
    public int QuotaPerMonth { get; set; } = 10000;
}

public class UpdateTenantRequest
{
    [MaxLength(200)]
    public string? Name { get; set; }

    [MaxLength(50)]
    public string? PlanTier { get; set; }

    public bool? IsActive { get; set; }

    [Range(1, 100_000_000)]
    public int? QuotaPerMonth { get; set; }
}


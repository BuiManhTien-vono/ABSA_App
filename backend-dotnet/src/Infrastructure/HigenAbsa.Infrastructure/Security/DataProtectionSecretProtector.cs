using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using HigenAbsa.SharedKernel.Security;

namespace HigenAbsa.Infrastructure.Security;

/// <summary>
/// Mã hóa và giải mã OAuth tokens tại tầng lưu trữ bằng ASP.NET Core Data Protection API.
/// Tương thích ngược với các bản ghi plaintext cũ thông qua tiền tố "enc:v1:".
/// </summary>
public sealed class DataProtectionSecretProtector : ISecretProtector
{
    private const string Prefix = "enc:v1:";
    private readonly IDataProtector _protector;
    private readonly ILogger<DataProtectionSecretProtector> _logger;

    public DataProtectionSecretProtector(
        IDataProtectionProvider provider,
        ILogger<DataProtectionSecretProtector> logger)
    {
        _protector = provider.CreateProtector("HigenAbsa.Secrets.OAuthTokens.v1");
        _logger = logger;
    }

    public string? Protect(string? plaintext)
    {
        if (string.IsNullOrEmpty(plaintext))
            return plaintext;

        if (plaintext.StartsWith(Prefix, StringComparison.Ordinal))
            return plaintext;

        return Prefix + _protector.Protect(plaintext);
    }

    public string? Unprotect(string? protectedValue)
    {
        if (string.IsNullOrEmpty(protectedValue))
            return protectedValue;

        if (!protectedValue.StartsWith(Prefix, StringComparison.Ordinal))
            return protectedValue;

        var cipher = protectedValue[Prefix.Length..];
        try
        {
            return _protector.Unprotect(cipher);
        }
        catch (CryptographicException ex)
        {
            _logger.LogError(ex, "Failed to unprotect encrypted secret token. Verify DataProtection key ring configuration.");
            throw;
        }
    }
}

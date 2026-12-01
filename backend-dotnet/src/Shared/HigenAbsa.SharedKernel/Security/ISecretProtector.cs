namespace HigenAbsa.SharedKernel.Security;

/// <summary>
/// Hợp đồng bảo vệ (mã hóa/giải mã) dữ liệu nhạy cảm như OAuth AccessToken / RefreshToken khi lưu trữ trong CSDL.
/// </summary>
public interface ISecretProtector
{
    string? Protect(string? plaintext);
    string? Unprotect(string? protectedValue);
}

/// <summary>
/// Triển khai không mã hóa dùng làm fallback cho môi trường kiểm thử cô lập trên RAM.
/// </summary>
public sealed class PassThroughSecretProtector : ISecretProtector
{
    public static readonly PassThroughSecretProtector Instance = new();

    public string? Protect(string? plaintext) => plaintext;
    public string? Unprotect(string? protectedValue) => protectedValue;
}

namespace Sugarista.Application.Common.Interfaces;

/// <summary>
/// Encrypts sensitive third-party credentials (S3 keys, payment terminal passwords)
/// at rest using ASP.NET Core DataProtection while remaining backward-compatible
/// with any existing plaintext rows in production databases.
/// </summary>
public interface ISecretProtector
{
    string? Protect(string? plaintext);

    string? Unprotect(string? stored);

    bool IsProtected(string? stored);
}

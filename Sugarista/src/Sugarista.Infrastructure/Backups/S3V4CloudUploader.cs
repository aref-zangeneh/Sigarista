using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Domain.Entities;

namespace Sugarista.Infrastructure.Backups;

/// <summary>
/// Zero-dependency AWS Signature Version 4 (S3-compatible) + Custom Webhook uploader.
/// Works natively with ArvanCloud, Liara, ParsPack, AWS S3, Cloudflare R2, and MinIO.
/// Includes strict SSRF protection (blocks loopback, RFC1918, link-local/metadata, and single-label hosts).
/// </summary>
public sealed class S3V4CloudUploader
{
    private readonly HttpClient _httpClient;
    private readonly ISecretProtector? _secretProtector;

    public S3V4CloudUploader(HttpClient httpClient, ISecretProtector? secretProtector = null)
    {
        _httpClient = httpClient;
        _secretProtector = secretProtector;
        _httpClient.Timeout = TimeSpan.FromMinutes(10);
    }

    public static async Task<(bool IsSafe, Uri? Uri, string? ErrorMessage)> ValidateOutboundEndpointAsync(
        string? rawUrl,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(rawUrl) || !Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var uri))
        {
            return (false, null, "آدرس Endpoint معتبر نیست.");
        }

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase))
        {
            return (false, null, "فقط پروتکل HTTP/HTTPS برای فضای ابری مجاز است.");
        }

        var host = uri.DnsSafeHost.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(host) ||
            host == "localhost" ||
            host.EndsWith(".localhost", StringComparison.Ordinal) ||
            host.EndsWith(".local", StringComparison.Ordinal) ||
            host.EndsWith(".internal", StringComparison.Ordinal) ||
            (!IPAddress.TryParse(host, out _) && !host.Contains('.', StringComparison.Ordinal)))
        {
            return (false, null, "ارسال درخواست به آدرس‌های داخلی یا محلی سرور مجاز نیست.");
        }

        IPAddress[] addresses;
        if (IPAddress.TryParse(host, out var directIp))
        {
            addresses = [directIp];
        }
        else
        {
            try
            {
                addresses = await Dns.GetHostAddressesAsync(host, cancellationToken);
            }
            catch (Exception)
            {
                return (false, null, "امکان شناسایی DNS برای دامنهٔ فضای ابری وجود ندارد.");
            }
        }

        if (addresses.Length == 0 || addresses.Any(IsDisallowedIp))
        {
            return (false, null, "آدرس IP مقصد در محدودهٔ خصوصی/داخلی قرار دارد و به دلایل امنیتی مسدود است.");
        }

        return (true, uri, null);
    }

    public static bool IsDisallowedIp(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
        {
            address = address.MapToIPv4();
        }

        if (IPAddress.IsLoopback(address) ||
            address.Equals(IPAddress.Any) ||
            address.Equals(IPAddress.None) ||
            address.Equals(IPAddress.IPv6Any) ||
            address.Equals(IPAddress.IPv6None) ||
            address.IsIPv6LinkLocal ||
            address.IsIPv6SiteLocal ||
            address.IsIPv6Multicast)
        {
            return true;
        }

        var bytes = address.GetAddressBytes();
        if (address.AddressFamily == AddressFamily.InterNetwork && bytes.Length == 4)
        {
            if (bytes[0] == 0 || bytes[0] == 10 || bytes[0] == 127 || bytes[0] >= 224)
            {
                return true;
            }

            if (bytes[0] == 100 && bytes[1] is >= 64 and <= 127)
            {
                return true;
            }

            if (bytes[0] == 169 && bytes[1] == 254)
            {
                return true;
            }

            if (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
            {
                return true;
            }

            if (bytes[0] == 192 && bytes[1] == 168)
            {
                return true;
            }

            return false;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6 && bytes.Length == 16)
        {
            if ((bytes[0] & 0xfe) == 0xfc)
            {
                return true;
            }
        }

        return false;
    }

    private string Unprotect(string? value) =>
        _secretProtector?.Unprotect(value) ?? value ?? string.Empty;

    public async Task<(bool Success, string Message)> TestConnectionAsync(
        BackupCloudTarget target,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var (isSafe, endpoint, ssrfError) = await ValidateOutboundEndpointAsync(target.EndpointUrl, cancellationToken);
            if (!isSafe || endpoint is null)
            {
                return (false, ssrfError ?? "آدرس فضای ابری معتبر نیست.");
            }

            var accessKey = Unprotect(target.AccessKey);
            var secretKey = Unprotect(target.SecretKey);

            if (target.Provider == BackupCloudProvider.CustomWebhook)
            {
                using var req = new HttpRequestMessage(HttpMethod.Head, endpoint);
                if (!string.IsNullOrWhiteSpace(secretKey))
                {
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secretKey);
                }
                using var res = await _httpClient.SendAsync(req, cancellationToken);
                return res.IsSuccessStatusCode || (int)res.StatusCode == 405
                    ? (true, $"اتصال به وب‌هوک برقرار شد (HTTP {(int)res.StatusCode}).")
                    : (false, $"پاسخ نامعتبر از وب‌هوک (HTTP {(int)res.StatusCode}).");
            }

            if (string.IsNullOrWhiteSpace(accessKey) || string.IsNullOrWhiteSpace(secretKey))
            {
                return (false, "Access Key و Secret Key برای اتصال S3 الزامی است.");
            }

            var objectPath = $"/{Uri.EscapeDataString(target.BucketName)}";
            var requestUri = new Uri(endpoint, objectPath);

            using var s3Req = CreateSignedS3Request(
                HttpMethod.Head,
                requestUri,
                target.Region,
                accessKey,
                secretKey,
                payloadHashHex: EmptyPayloadHashHex);

            using var s3Res = await _httpClient.SendAsync(s3Req, cancellationToken);
            if (s3Res.IsSuccessStatusCode)
            {
                return (true, $"اتصال به باکت «{target.BucketName}» با موفقیت تایید شد.");
            }

            return (false, $"خطای سرویس ابری (HTTP {(int)s3Res.StatusCode}). کلیدها، نام باکت و دسترسی را بررسی کنید.");
        }
        catch (Exception)
        {
            return (false, "خطای اتصال به فضای ابری. آدرس Endpoint و شبکه را بررسی کنید.");
        }
    }

    public async Task<(bool Success, string ObjectKey, string Message)> UploadFileAsync(
        BackupCloudTarget target,
        string localFilePath,
        string fileName,
        string sha256Hex,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var objectKey = $"{target.KeyPrefix}{fileName}".TrimStart('/');
            var (isSafe, endpoint, ssrfError) = await ValidateOutboundEndpointAsync(target.EndpointUrl, cancellationToken);
            if (!isSafe || endpoint is null)
            {
                return (false, objectKey, ssrfError ?? "آدرس فضای ابری معتبر نیست.");
            }

            var accessKey = Unprotect(target.AccessKey);
            var secretKey = Unprotect(target.SecretKey);

            if (target.Provider == BackupCloudProvider.CustomWebhook)
            {
                await using var fileStream = File.OpenRead(localFilePath);
                using var content = new StreamContent(fileStream);
                content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
                using var req = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = content };
                req.Headers.Add("X-Backup-FileName", fileName);
                req.Headers.Add("X-Backup-Sha256", sha256Hex);
                if (!string.IsNullOrWhiteSpace(secretKey))
                {
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", secretKey);
                }

                using var res = await _httpClient.SendAsync(req, cancellationToken);
                return res.IsSuccessStatusCode
                    ? (true, objectKey, "فایل بکاپ با موفقیت به وب‌هوک ارسال شد.")
                    : (false, objectKey, $"خطا در ارسال به وب‌هوک (HTTP {(int)res.StatusCode}).");
            }

            if (string.IsNullOrWhiteSpace(accessKey) || string.IsNullOrWhiteSpace(secretKey))
            {
                return (false, objectKey, "Access Key یا Secret Key تنظیم نشده است.");
            }

            var encodedKey = string.Join('/', objectKey.Split('/').Select(Uri.EscapeDataString));
            var requestUri = new Uri(endpoint, $"/{Uri.EscapeDataString(target.BucketName)}/{encodedKey}");

            await using var stream = File.OpenRead(localFilePath);
            using var streamContent = new StreamContent(stream);
            streamContent.Headers.ContentType = new MediaTypeHeaderValue("application/zip");

            using var s3Req = CreateSignedS3Request(
                HttpMethod.Put,
                requestUri,
                target.Region,
                accessKey,
                secretKey,
                payloadHashHex: sha256Hex.ToLowerInvariant());
            s3Req.Content = streamContent;

            using var s3Res = await _httpClient.SendAsync(s3Req, cancellationToken);
            if (s3Res.IsSuccessStatusCode)
            {
                return (true, objectKey, "بکاپ با موفقیت در فضای ابری ذخیره شد.");
            }

            return (false, objectKey, $"خطای آپلود ابری (HTTP {(int)s3Res.StatusCode}).");
        }
        catch (Exception ex)
        {
            return (false, string.Empty, $"خطای آپلود به فضای ابری: {ex.Message}");
        }
    }

    private const string EmptyPayloadHashHex = "e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855";

    private static HttpRequestMessage CreateSignedS3Request(
        HttpMethod method,
        Uri uri,
        string region,
        string accessKey,
        string secretKey,
        string payloadHashHex)
    {
        var now = DateTimeOffset.UtcNow;
        var amzDate = now.ToString("yyyyMMddTHHmmssZ", CultureInfo.InvariantCulture);
        var dateStamp = now.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
        var resolvedRegion = string.IsNullOrWhiteSpace(region) ? "us-east-1" : region.Trim();
        var hostHeader = uri.IsDefaultPort ? uri.Host : $"{uri.Host}:{uri.Port}";

        var canonicalUri = uri.AbsolutePath;
        var canonicalQuery = string.Empty;
        var canonicalHeaders =
            $"host:{hostHeader}\n" +
            $"x-amz-content-sha256:{payloadHashHex}\n" +
            $"x-amz-date:{amzDate}\n";
        const string signedHeaders = "host;x-amz-content-sha256;x-amz-date";

        var canonicalRequest =
            $"{method.Method}\n" +
            $"{canonicalUri}\n" +
            $"{canonicalQuery}\n" +
            $"{canonicalHeaders}\n" +
            $"{signedHeaders}\n" +
            $"{payloadHashHex}";

        var credentialScope = $"{dateStamp}/{resolvedRegion}/s3/aws4_request";
        var stringToSign =
            $"AWS4-HMAC-SHA256\n" +
            $"{amzDate}\n" +
            $"{credentialScope}\n" +
            $"{Sha256Hex(canonicalRequest)}";

        var signingKey = GetSignatureKey(secretKey, dateStamp, resolvedRegion, "s3");
        var signature = ToHex(HmacSha256(signingKey, stringToSign));

        var authHeader =
            $"AWS4-HMAC-SHA256 Credential={accessKey}/{credentialScope}, SignedHeaders={signedHeaders}, Signature={signature}";

        var request = new HttpRequestMessage(method, uri);
        request.Headers.Host = hostHeader;
        request.Headers.TryAddWithoutValidation("x-amz-date", amzDate);
        request.Headers.TryAddWithoutValidation("x-amz-content-sha256", payloadHashHex);
        request.Headers.TryAddWithoutValidation("Authorization", authHeader);
        return request;
    }

    private static byte[] GetSignatureKey(string secretKey, string dateStamp, string region, string service)
    {
        var kDate = HmacSha256(Encoding.UTF8.GetBytes("AWS4" + secretKey), dateStamp);
        var kRegion = HmacSha256(kDate, region);
        var kService = HmacSha256(kRegion, service);
        return HmacSha256(kService, "aws4_request");
    }

    private static byte[] HmacSha256(byte[] key, string data)
    {
        using var hmac = new HMACSHA256(key);
        return hmac.ComputeHash(Encoding.UTF8.GetBytes(data));
    }

    private static string Sha256Hex(string text)
        => ToHex(SHA256.HashData(Encoding.UTF8.GetBytes(text)));

    private static string ToHex(byte[] bytes)
        => Convert.ToHexString(bytes).ToLowerInvariant();
}

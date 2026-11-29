using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Sugarista.Domain.Entities;

namespace Sugarista.Infrastructure.Backups;

/// <summary>
/// Zero-dependency AWS Signature Version 4 (S3-compatible) + Custom Webhook uploader.
/// Works natively with ArvanCloud, Liara, ParsPack, AWS S3, Cloudflare R2, and MinIO.
/// </summary>
public sealed class S3V4CloudUploader
{
    private readonly HttpClient _httpClient;

    public S3V4CloudUploader(HttpClient httpClient)
    {
        _httpClient = httpClient;
        _httpClient.Timeout = TimeSpan.FromMinutes(10);
    }

    public async Task<(bool Success, string Message)> TestConnectionAsync(
        BackupCloudTarget target,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (target.Provider == BackupCloudProvider.CustomWebhook)
            {
                using var req = new HttpRequestMessage(HttpMethod.Head, target.EndpointUrl);
                if (!string.IsNullOrWhiteSpace(target.SecretKey))
                {
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", target.SecretKey);
                }
                using var res = await _httpClient.SendAsync(req, cancellationToken);
                return res.IsSuccessStatusCode || (int)res.StatusCode == 405
                    ? (true, $"اتصال به وب‌هوک برقرار شد (HTTP {(int)res.StatusCode}).")
                    : (false, $"پاسخ نامعتبر از وب‌هوک (HTTP {(int)res.StatusCode}).");
            }

            if (string.IsNullOrWhiteSpace(target.AccessKey) || string.IsNullOrWhiteSpace(target.SecretKey))
            {
                return (false, "Access Key و Secret Key برای اتصال S3 الزامی است.");
            }

            var endpoint = new Uri(target.EndpointUrl);
            var objectPath = $"/{Uri.EscapeDataString(target.BucketName)}";
            var requestUri = new Uri(endpoint, objectPath);

            using var s3Req = CreateSignedS3Request(
                HttpMethod.Head,
                requestUri,
                target.Region,
                target.AccessKey,
                target.SecretKey,
                payloadHashHex: EmptyPayloadHashHex);

            using var s3Res = await _httpClient.SendAsync(s3Req, cancellationToken);
            if (s3Res.IsSuccessStatusCode)
            {
                return (true, $"اتصال به باکت «{target.BucketName}» با موفقیت تایید شد.");
            }

            var errBody = await s3Res.Content.ReadAsStringAsync(cancellationToken);
            var snippet = errBody.Length > 180 ? errBody[..180] : errBody;
            return (false, $"خطای سرویس ابری (HTTP {(int)s3Res.StatusCode}): {snippet}");
        }
        catch (Exception ex)
        {
            return (false, $"خطای اتصال به فضای ابری: {ex.Message}");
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

            if (target.Provider == BackupCloudProvider.CustomWebhook)
            {
                await using var fileStream = File.OpenRead(localFilePath);
                using var content = new StreamContent(fileStream);
                content.Headers.ContentType = new MediaTypeHeaderValue("application/zip");
                using var req = new HttpRequestMessage(HttpMethod.Post, target.EndpointUrl) { Content = content };
                req.Headers.Add("X-Backup-FileName", fileName);
                req.Headers.Add("X-Backup-Sha256", sha256Hex);
                if (!string.IsNullOrWhiteSpace(target.SecretKey))
                {
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", target.SecretKey);
                }

                using var res = await _httpClient.SendAsync(req, cancellationToken);
                return res.IsSuccessStatusCode
                    ? (true, objectKey, "فایل بکاپ با موفقیت به وب‌هوک ارسال شد.")
                    : (false, objectKey, $"خطا در ارسال به وب‌هوک (HTTP {(int)res.StatusCode}).");
            }

            if (string.IsNullOrWhiteSpace(target.AccessKey) || string.IsNullOrWhiteSpace(target.SecretKey))
            {
                return (false, objectKey, "Access Key یا Secret Key تنظیم نشده است.");
            }

            var endpoint = new Uri(target.EndpointUrl);
            var encodedKey = string.Join('/', objectKey.Split('/').Select(Uri.EscapeDataString));
            var requestUri = new Uri(endpoint, $"/{Uri.EscapeDataString(target.BucketName)}/{encodedKey}");

            await using var stream = File.OpenRead(localFilePath);
            using var streamContent = new StreamContent(stream);
            streamContent.Headers.ContentType = new MediaTypeHeaderValue("application/zip");

            using var s3Req = CreateSignedS3Request(
                HttpMethod.Put,
                requestUri,
                target.Region,
                target.AccessKey,
                target.SecretKey,
                payloadHashHex: sha256Hex.ToLowerInvariant());
            s3Req.Content = streamContent;

            using var s3Res = await _httpClient.SendAsync(s3Req, cancellationToken);
            if (s3Res.IsSuccessStatusCode)
            {
                return (true, objectKey, "بکاپ با موفقیت در فضای ابری ذخیره شد.");
            }

            var body = await s3Res.Content.ReadAsStringAsync(cancellationToken);
            var shortBody = body.Length > 200 ? body[..200] : body;
            return (false, objectKey, $"خطای آپلود ابری (HTTP {(int)s3Res.StatusCode}): {shortBody}");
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

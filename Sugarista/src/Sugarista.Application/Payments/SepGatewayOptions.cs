using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Sugarista.Application.Payments;

public sealed record SepSettlementIbanRule
{
    public string Iban { get; init; } = string.Empty;

    /// <summary>"Percent" | "FixedRial" | "Remainder"</summary>
    public string ShareMode { get; init; } = "Percent";

    /// <summary>Percentage (0..100) for Percent mode, or Rial integer for FixedRial mode.</summary>
    public decimal ShareValue { get; init; }

    /// <summary>Optional 30-digit government PurchaseId. Empty for ordinary accounts.</summary>
    public string? PurchaseId { get; init; }

    /// <summary>Friendly admin label (e.g. "حساب اصلی کافه", "حساب شریک").</summary>
    public string? Label { get; init; }
}

/// <summary>
/// Full dynamic configuration for Saman Electronic Payment (SEP / sep.shaparak.ir),
/// covering official docs: IPG v3.6, Neo-PG, Multi-Account Settlement, and Government Purchase.
/// </summary>
public sealed record SepGatewayOptions
{
    public const string DefaultTokenEndpoint = "https://sep.shaparak.ir/onlinepg/onlinepg";
    public const string DefaultPaymentPageUrl = "https://sep.shaparak.ir/OnlinePG/OnlinePG";
    public const string DefaultSendTokenUrl = "https://sep.shaparak.ir/OnlinePG/SendToken";
    public const string DefaultVerifyEndpoint = "https://sep.shaparak.ir/verifyTxnRandomSessionkey/ipg/VerifyTransaction";
    public const string DefaultReverseEndpoint = "https://sep.shaparak.ir/verifyTxnRandomSessionkey/ipg/ReverseTransaction";
    public const string ThirtyZerosPurchaseId = "000000000000000000000000000000";

    /// <summary>"PostForm" (default, supports GetMethod &amp; Neo-PG) | "GetSendToken"</summary>
    public string RedirectMethod { get; init; } = "PostForm";

    /// <summary>When true (with PostForm), SEP sends callback parameters via GET QueryString instead of POST form.</summary>
    public bool GetMethodCallback { get; init; } = false;

    /// <summary>When true, honors the X-IPG-Url response header returned by SEP for neo-pg terminals.</summary>
    public bool UseNeoPg { get; init; } = false;

    /// <summary>Token validity in minutes (SEP allowed range: 20 to 3600; default 20).</summary>
    public int TokenExpiryInMin { get; init; } = 20;

    /// <summary>Send buyer CellNumber to SEP so returning buyers can pick their saved bank cards.</summary>
    public bool SendCellNumber { get; init; } = true;

    /// <summary>Generate cryptographic TxnRandomSessionKey per token and verify it during VerifyTransaction.</summary>
    public bool UseTxnRandomSessionKey { get; init; } = true;

    /// <summary>Currency conversion multiplier: 10 converts Toman -> Rial (default for Sugarista); 1 keeps Rial.</summary>
    public int AmountMultiplier { get; init; } = 10;

    /// <summary>"Single" (default) | "MultiAccount" (up to 9 IBANs) | "Government" (TranType=Government + PurchaseId)</summary>
    public string SettlementMode { get; init; } = "Single";

    /// <summary>Optional Wage in Rials (only sent when &gt; 0).</summary>
    public long WageRials { get; init; } = 0;

    /// <summary>Up to 9 settlement IBAN rules for MultiAccount or Government mode.</summary>
    public List<SepSettlementIbanRule> SettlementIbans { get; init; } = [];

    /// <summary>Optional up to 10 MD5 card hashes (HashedCardNumber) — plaintext card numbers are NEVER stored.</summary>
    public List<string> AllowedCardHashes { get; init; } = [];

    /// <summary>Optional merchant reporting tags (max 50 chars each in SEP merchant portal).</summary>
    public string? ResNum1Template { get; init; } = "{TrackingCode}";
    public string? ResNum2Template { get; init; } = "Sugarista";
    public string? ResNum3Template { get; init; }
    public string? ResNum4Template { get; init; }

    public string TokenEndpointUrl { get; init; } = DefaultTokenEndpoint;
    public string PaymentPageUrl { get; init; } = DefaultPaymentPageUrl;
    public string SendTokenUrl { get; init; } = DefaultSendTokenUrl;
    public string VerifyEndpointUrl { get; init; } = DefaultVerifyEndpoint;
    public string ReverseEndpointUrl { get; init; } = DefaultReverseEndpoint;

    /// <summary>Retries on VerifyTransaction network timeout / 5xx (1..5; never retries negative ResultCode).</summary>
    public int VerifyRetryCount { get; init; } = 3;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = false,
    };

    private static readonly Regex IbanRegex = new(@"^IR\d{24}$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
    private static readonly Regex PurchaseIdRegex = new(@"^\d{30}$", RegexOptions.Compiled);
    private static readonly Regex Md5HexRegex = new(@"^[0-9A-Fa-f]{32}$", RegexOptions.Compiled);

    public static SepGatewayOptions Parse(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return new SepGatewayOptions();
        }

        try
        {
            var parsed = JsonSerializer.Deserialize<SepGatewayOptions>(json, JsonOptions);
            return (parsed ?? new SepGatewayOptions()).Normalize();
        }
        catch
        {
            return new SepGatewayOptions();
        }
    }

    public string Serialize() => JsonSerializer.Serialize(Normalize(), JsonOptions);

    public SepGatewayOptions Normalize()
    {
        var redirectMethod = string.Equals(RedirectMethod, "GetSendToken", StringComparison.OrdinalIgnoreCase)
            ? "GetSendToken"
            : "PostForm";

        var settlementMode = SettlementMode?.Trim().ToLowerInvariant() switch
        {
            "multiaccount" => "MultiAccount",
            "government" => "Government",
            _ => "Single",
        };

        var normalizedIbans = (SettlementIbans ?? [])
            .Where(r => !string.IsNullOrWhiteSpace(r.Iban))
            .Take(9)
            .Select(r => new SepSettlementIbanRule
            {
                Iban = NormalizeIban(r.Iban),
                ShareMode = r.ShareMode?.Trim().ToLowerInvariant() switch
                {
                    "fixedrial" => "FixedRial",
                    "remainder" => "Remainder",
                    _ => "Percent",
                },
                ShareValue = Math.Max(0m, r.ShareValue),
                PurchaseId = string.IsNullOrWhiteSpace(r.PurchaseId) ? null : r.PurchaseId.Trim(),
                Label = string.IsNullOrWhiteSpace(r.Label) ? null : r.Label.Trim(),
            })
            .ToList();

        var normalizedHashes = (AllowedCardHashes ?? [])
            .Where(h => !string.IsNullOrWhiteSpace(h))
            .Select(h => h.Trim().ToUpperInvariant())
            .Where(h => Md5HexRegex.IsMatch(h))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(10)
            .ToList();

        return this with
        {
            RedirectMethod = redirectMethod,
            GetMethodCallback = redirectMethod == "PostForm" && GetMethodCallback,
            TokenExpiryInMin = Math.Clamp(TokenExpiryInMin <= 0 ? 20 : TokenExpiryInMin, 20, 3600),
            AmountMultiplier = AmountMultiplier == 1 ? 1 : 10,
            SettlementMode = settlementMode,
            WageRials = Math.Max(0, WageRials),
            SettlementIbans = normalizedIbans,
            AllowedCardHashes = normalizedHashes,
            ResNum1Template = TrimLimit(ResNum1Template, 50),
            ResNum2Template = TrimLimit(ResNum2Template, 50),
            ResNum3Template = TrimLimit(ResNum3Template, 50),
            ResNum4Template = TrimLimit(ResNum4Template, 50),
            TokenEndpointUrl = NormalizeHttpsUrl(TokenEndpointUrl, DefaultTokenEndpoint),
            PaymentPageUrl = NormalizeHttpsUrl(PaymentPageUrl, DefaultPaymentPageUrl),
            SendTokenUrl = NormalizeHttpsUrl(SendTokenUrl, DefaultSendTokenUrl),
            VerifyEndpointUrl = NormalizeHttpsUrl(VerifyEndpointUrl, DefaultVerifyEndpoint),
            ReverseEndpointUrl = NormalizeHttpsUrl(ReverseEndpointUrl, DefaultReverseEndpoint),
            VerifyRetryCount = Math.Clamp(VerifyRetryCount <= 0 ? 3 : VerifyRetryCount, 1, 5),
        };
    }

    public IReadOnlyList<string> Validate(string? terminalId, string? callbackUrl)
    {
        var errors = new List<string>();
        var norm = Normalize();

        if (string.IsNullOrWhiteSpace(terminalId) || !long.TryParse(terminalId.Trim(), out var parsedTid) || parsedTid <= 0)
        {
            errors.Add("شماره ترمینال سپ (TerminalId) باید یک عدد صحیح مثبت باشد.");
        }

        if (string.IsNullOrWhiteSpace(callbackUrl) || !Uri.TryCreate(callbackUrl.Trim(), UriKind.Absolute, out var cbUri)
            || (cbUri.Scheme != Uri.UriSchemeHttps && cbUri.Scheme != Uri.UriSchemeHttp))
        {
            errors.Add("آدرس کال‌بک (RedirectUrl) معتبر نیست.");
        }
        else
        {
            var maxLen = norm.GetMethodCallback ? 1538 : 2083;
            if (callbackUrl.Trim().Length > maxLen)
            {
                errors.Add($"طول آدرس کال‌بک در این حالت نمی‌تواند بیشتر از {maxLen} کاراکتر باشد.");
            }
        }

        if (norm.SettlementMode is "MultiAccount" or "Government")
        {
            if (norm.SettlementIbans.Count == 0)
            {
                errors.Add("در حالت تسهیم چندحسابی یا دولتی حداقل یک شماره شبا باید تعریف شود.");
            }

            if (norm.SettlementIbans.Count > 9)
            {
                errors.Add("درگاه سپ حداکثر ۹ حساب شبا برای تسهیم پشتیبانی می‌کند.");
            }

            for (var i = 0; i < norm.SettlementIbans.Count; i++)
            {
                var rule = norm.SettlementIbans[i];
                if (!IbanRegex.IsMatch(rule.Iban))
                {
                    errors.Add($"شماره شبا ردیف {i + 1} نامعتبر است (باید با IR شروع شده و ۲۶ کاراکتر باشد).");
                }

                if (!string.IsNullOrWhiteSpace(rule.PurchaseId) && !PurchaseIdRegex.IsMatch(rule.PurchaseId))
                {
                    errors.Add($"شناسه واریز (PurchaseId) ردیف {i + 1} باید دقیقاً ۳۰ رقم عددی باشد.");
                }
            }

            if (norm.SettlementMode == "Government" && norm.SettlementIbans.Count > 0)
            {
                var first = norm.SettlementIbans[0];
                if (string.IsNullOrWhiteSpace(first.PurchaseId) || !PurchaseIdRegex.IsMatch(first.PurchaseId))
                {
                    errors.Add("در تراکنش دولتی، ردیف اول باید شبای دولتی همراه با شناسه ۳۰ رقمی معتبر (PurchaseId) باشد.");
                }
            }

            var percentSum = norm.SettlementIbans
                .Where(r => r.ShareMode == "Percent")
                .Sum(r => r.ShareValue);
            var hasRemainder = norm.SettlementIbans.Any(r => r.ShareMode == "Remainder");
            var hasFixed = norm.SettlementIbans.Any(r => r.ShareMode == "FixedRial");
            if (!hasRemainder && !hasFixed && Math.Abs(percentSum - 100m) > 0.01m)
            {
                errors.Add($"مجموع درصدهای تسهیم باید دقیقاً ۱۰۰٪ باشد (مجموع فعلی: {percentSum:0.##}٪).");
            }
            if (percentSum > 100.01m)
            {
                errors.Add("مجموع درصدهای تسهیم نمی‌تواند بیشتر از ۱۰۰٪ باشد.");
            }
        }

        return errors;
    }

    public static string NormalizeIban(string raw)
    {
        var clean = Regex.Replace(raw ?? string.Empty, @"[\s\-]", "").ToUpperInvariant();
        if (!clean.StartsWith("IR", StringComparison.Ordinal) && clean.Length == 24 && clean.All(char.IsDigit))
        {
            clean = "IR" + clean;
        }
        return clean;
    }

    /// <summary>
    /// Computes uppercase 32-char MD5 hex hash of a 16-digit card number per SEP PDF v3.6 page 24.
    /// The raw PAN is never stored anywhere.
    /// </summary>
    public static (string Md5Hash, string MaskedPan) HashCardNumberMd5(string rawCardNumber)
    {
        var digits = NormalizeDigits(rawCardNumber);
        if (digits.Length != 16)
        {
            throw new ArgumentException("شماره کارت باید دقیقاً ۱۶ رقم باشد.");
        }

        var hashBytes = MD5.HashData(Encoding.UTF8.GetBytes(digits));
        var hex = Convert.ToHexString(hashBytes); // uppercase 32-char hex
        var masked = $"{digits[..6]}******{digits[12..]}";
        return (hex, masked);
    }

    public static string? NormalizeIranCellNumber(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone)) return null;
        var digits = NormalizeDigits(phone);
        if (digits.StartsWith("0098", StringComparison.Ordinal) && digits.Length == 14)
        {
            digits = digits[4..];
        }
        else if (digits.StartsWith("98", StringComparison.Ordinal) && digits.Length == 12)
        {
            digits = digits[2..];
        }
        else if (digits.StartsWith("0", StringComparison.Ordinal) && digits.Length == 11)
        {
            digits = digits[1..];
        }

        return digits.Length == 10 && digits.StartsWith("9", StringComparison.Ordinal)
            ? digits
            : null;
    }

    public static string NormalizeDigits(string input)
    {
        if (string.IsNullOrEmpty(input)) return string.Empty;
        var sb = new StringBuilder(input.Length);
        foreach (var ch in input)
        {
            if (ch is >= '0' and <= '9') sb.Append(ch);
            else if (ch is >= '۰' and <= '۹') sb.Append((char)('0' + (ch - '۰')));
            else if (ch is >= '٠' and <= '٩') sb.Append((char)('0' + (ch - '٠')));
        }
        return sb.ToString();
    }

    private static string? TrimLimit(string? value, int maxLen)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var trimmed = value.Trim();
        return trimmed.Length <= maxLen ? trimmed : trimmed[..maxLen];
    }

    private static string NormalizeHttpsUrl(string? candidate, string fallback)
    {
        if (string.IsNullOrWhiteSpace(candidate)) return fallback;
        var trimmed = candidate.Trim();
        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) &&
            uri.Scheme == Uri.UriSchemeHttps)
        {
            return trimmed;
        }
        return fallback;
    }
}

public sealed record SepSettlementIbanEntry(
    string IBAN,
    long Amount,
    string? PurchaseId = null);

public static class SepSettlementCalculator
{
    /// <summary>
    /// Computes exact integer Rial amounts across up to 9 IBANs whose sum strictly
    /// equals <paramref name="totalAmountRials"/>, honoring SEP Multi-Account &amp; Government rules.
    /// </summary>
    public static IReadOnlyList<SepSettlementIbanEntry> BuildSettlementPayload(
        long totalAmountRials,
        SepGatewayOptions options)
    {
        var norm = options.Normalize();
        if (norm.SettlementMode == "Single" || norm.SettlementIbans.Count == 0 || totalAmountRials <= 0)
        {
            return [];
        }

        var rules = norm.SettlementIbans;
        var amounts = new long[rules.Count];
        long allocated = 0;
        int remainderIndex = -1;

        // 1. Fixed Rial shares first
        for (var i = 0; i < rules.Count; i++)
        {
            if (rules[i].ShareMode == "FixedRial")
            {
                var amt = Math.Min(Math.Max(0, (long)Math.Round(rules[i].ShareValue)), Math.Max(0, totalAmountRials - allocated));
                amounts[i] = amt;
                allocated += amt;
            }
            else if (rules[i].ShareMode == "Remainder" && remainderIndex < 0)
            {
                remainderIndex = i;
            }
        }

        // 2. Percent shares
        for (var i = 0; i < rules.Count; i++)
        {
            if (rules[i].ShareMode == "Percent")
            {
                var raw = (long)Math.Floor(totalAmountRials * (rules[i].ShareValue / 100m));
                var amt = Math.Min(Math.Max(0, raw), Math.Max(0, totalAmountRials - allocated));
                amounts[i] = amt;
                allocated += amt;
            }
        }

        // 3. Assign any remaining Rials (from rounding or explicit Remainder rule) so total matches 100%
        var diff = totalAmountRials - allocated;
        if (diff > 0)
        {
            var targetIdx = remainderIndex >= 0 ? remainderIndex : rules.Count - 1;
            amounts[targetIdx] += diff;
        }

        var anyHasPurchaseId = norm.SettlementMode == "Government"
            || rules.Any(r => !string.IsNullOrWhiteSpace(r.PurchaseId));

        var result = new List<SepSettlementIbanEntry>(rules.Count);
        for (var i = 0; i < rules.Count; i++)
        {
            if (amounts[i] <= 0) continue;

            // Per SEP Multi-Account PDF page 4: if ANY IBAN has a government PurchaseId,
            // ordinary IBANs MUST send 30 zeros ("000...000").
            string? purchaseId = null;
            if (anyHasPurchaseId)
            {
                purchaseId = !string.IsNullOrWhiteSpace(rules[i].PurchaseId)
                    ? rules[i].PurchaseId
                    : SepGatewayOptions.ThirtyZerosPurchaseId;
            }

            result.Add(new SepSettlementIbanEntry(rules[i].Iban, amounts[i], purchaseId));
        }

        return result;
    }
}

public static class SepStatusMessages
{
    public static string DescribeCallbackState(string? state, int? status)
    {
        if (status.HasValue)
        {
            return status.Value switch
            {
                1 => "کاربر از ادامه پرداخت انصراف داد.",
                2 => "پرداخت با موفقیت انجام شد.",
                3 => "پرداخت انجام نشد.",
                4 => "مهلت انجام پرداخت به پایان رسید (کاربر پاسخی ارسال نکرد).",
                5 => "پارامترهای ارسالی به درگاه نامعتبر است.",
                8 => "آدرس IP سرور پذیرنده نزد پرداخت الکترونیک سامان مجاز نیست.",
                10 => "توکن پرداخت یافت نشد یا منقضی شده است.",
                11 => "برای این شماره ترمینال فقط تراکنش‌های توکنی مجاز است.",
                12 => "شماره ترمینال ارسالی یافت نشد.",
                21 => "محدودیت‌های مدل تسهیم چندحسابی رعایت نشده است.",
                _ => $"خطای درگاه سامان (کد {status.Value}).",
            };
        }

        return (state ?? string.Empty).Trim().ToUpperInvariant() switch
        {
            "OK" => "پرداخت با موفقیت انجام شد.",
            "CANCELEDBYUSER" => "کاربر از ادامه پرداخت انصراف داد.",
            "FAILED" => "پرداخت انجام نشد.",
            "SESSIONISNULL" => "مهلت انجام پرداخت به پایان رسید.",
            "INVALIDPARAMETERS" => "پارامترهای ارسالی به درگاه نامعتبر است.",
            "MERCHANTIPADDRESSISINVALID" => "آدرس IP سرور پذیرنده نزد سپ مجاز نیست.",
            "TOKENNOTFOUND" => "توکن پرداخت یافت نشد یا منقضی شده است.",
            "TOKENREQUIRED" => "برای این ترمینال فقط تراکنش‌های توکنی مجاز است.",
            "TERMINALNOTFOUND" => "شماره ترمینال یافت نشد.",
            "MULTISETTLEPOLICYERRORS" => "محدودیت‌های مدل تسهیم چندحسابی رعایت نشده است.",
            _ => string.IsNullOrWhiteSpace(state) ? "تراکنش بانکی ناموفق بود." : $"وضعیت درگاه: {state}",
        };
    }

    public static string DescribeVerifyOrReverseCode(int code, string? bankDescription = null) => code switch
    {
        0 => "عملیات با موفقیت انجام شد.",
        2 => "درخواست تکراری است (تراکنش قبلاً تایید یا برگشت شده است).",
        5 => "تراکنش قبلاً برگشت خورده است.",
        -2 => "تراکنش در سیستم بانک یافت نشد.",
        -6 => "بیش از ۳۰ دقیقه از زمان اجرای تراکنش گذشته است و امکان تایید وجود ندارد.",
        -104 => "ترمینال ارسالی غیرفعال است.",
        -105 => "ترمینال ارسالی در سیستم پرداخت الکترونیک سامان موجود نیست.",
        -106 => "آدرس IP سرور درخواستی نزد سپ مجاز نمی‌باشد.",
        _ => string.IsNullOrWhiteSpace(bankDescription)
            ? $"خطای وب‌سرویس سپ (کد {code})."
            : $"{bankDescription} (کد {code})",
    };
}

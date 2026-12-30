using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Sugarista.Api.Services;

public sealed record PrintAgentBundleRequest(
    string ServerUrl,
    string ApiKey,
    string PrinterName,
    int PollSeconds = 1);

/// <summary>
/// Builds a self-contained, ready-to-run macOS ZIP bundle for the Sugarista
/// thermal print agent — pre-filled with the server URL, active PrintAgent API key,
/// selected printer name, bundled Vazirmatn fonts, and double-click .command launchers.
/// </summary>
public sealed class PrintAgentPackageBuilder
{
    private const string RootFolder = "Sugarista-PrintAgent";
    private const int UnixFileExecutable = unchecked((int)(0x81ED << 16)); // -rwxr-xr-x (0100755)
    private const int UnixFileRegular = unchecked((int)(0x81A4 << 16));    // -rw-r--r-- (0100644)

    private static readonly Regex SafePrinterNameRegex = new(@"^[A-Za-z0-9._\-@]+$", RegexOptions.Compiled);

    private static readonly string[] RequiredBundleFiles =
    [
        "agent.js",
        "agent-helpers.cjs",
        "render.py",
        "qr_matrix.py",
        "fonts/Vazirmatn-Regular.ttf",
        "fonts/Vazirmatn-Bold.ttf",
        "fonts/OFL.txt",
    ];

    private static readonly JsonSerializerOptions ConfigJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly string _bundleSourceDir;

    public PrintAgentPackageBuilder(IHostEnvironment environment)
        : this(ResolveDefaultBundleDir(environment))
    {
    }

    public PrintAgentPackageBuilder(string bundleSourceDir)
    {
        _bundleSourceDir = bundleSourceDir;
    }

    private static string ResolveDefaultBundleDir(IHostEnvironment environment)
    {
        var outputCandidate = Path.Combine(AppContext.BaseDirectory, "PrintAgentBundle");
        if (Directory.Exists(outputCandidate))
        {
            return outputCandidate;
        }

        var contentCandidate = Path.Combine(environment.ContentRootPath, "PrintAgentBundle");
        if (Directory.Exists(contentCandidate))
        {
            return contentCandidate;
        }

        return outputCandidate;
    }

    public bool IsBundleAvailable()
    {
        return RequiredBundleFiles.All(rel => File.Exists(Path.Combine(_bundleSourceDir, rel)));
    }

    public static string SanitizePrinterName(string? raw)
    {
        var trimmed = (raw ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return "GA-E200I";
        }

        if (trimmed.Length > 80 || !SafePrinterNameRegex.IsMatch(trimmed))
        {
            throw new ArgumentException(
                "نام چاپگر فقط می‌تواند شامل حروف انگلیسی، اعداد، خط تیره (-)، آندرلاین (_) و نقطه (.) باشد.",
                nameof(raw));
        }

        return trimmed;
    }

    public static string SanitizeServerUrl(string? raw)
    {
        var trimmed = (raw ?? string.Empty).Trim().TrimEnd('/');
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) ||
            string.IsNullOrWhiteSpace(uri.Host))
        {
            throw new ArgumentException(
                "آدرس سرور معتبر نیست (مثال: https://sugarista.ir).",
                nameof(raw));
        }

        return trimmed;
    }

    public byte[] BuildMacOsZip(PrintAgentBundleRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.ApiKey))
        {
            throw new InvalidOperationException("کلید اتصال ایجنت چاپگر (PrintAgent:ApiKey) روی سرور تنظیم نشده است.");
        }

        if (!IsBundleAvailable())
        {
            throw new InvalidOperationException("فایل‌های بستهٔ ایجنت چاپگر روی سرور یافت نشدند.");
        }

        var serverUrl = SanitizeServerUrl(request.ServerUrl);
        var printerName = SanitizePrinterName(request.PrinterName);
        var pollSeconds = Math.Clamp(request.PollSeconds, 1, 15);

        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            // 1. Runtime source files + Vazirmatn Persian fonts
            foreach (var relPath in RequiredBundleFiles)
            {
                var fullPath = Path.Combine(_bundleSourceDir, relPath);
                var bytes = File.ReadAllBytes(fullPath);
                AddBytesEntry(archive, $"{RootFolder}/{relPath}", bytes, executable: false);
            }

            // 2. Pre-configured config.json ready for instant use
            var configObj = new
            {
                serverUrl,
                apiKey = request.ApiKey.Trim(),
                printerName,
                pollSeconds,
                maxJobsPerPoll = 10,
                printTimeoutSeconds = 60,
                localPort = 9101,
                printOptions = new[]
                {
                    "-o", "PageSize=X72MMY2000MM",
                    "-o", "PageType=Variable",
                    "-o", "CutType=DocCutMode",
                },
            };
            var configJson = JsonSerializer.Serialize(configObj, ConfigJsonOptions) + "\n";
            AddTextEntry(archive, $"{RootFolder}/config.json", configJson, executable: false);

            // 3. Upgraded macOS installer & runner scripts (LF line endings, +x executable bit)
            AddTextEntry(archive, $"{RootFolder}/install.sh", BuildInstallSh(), executable: true);
            AddTextEntry(archive, $"{RootFolder}/run.sh", BuildRunSh(), executable: true);

            // 4. Double-click macOS .command launchers
            AddTextEntry(archive, $"{RootFolder}/1-Install-and-Start-Printer.command", BuildInstallCommand(), executable: true);
            AddTextEntry(archive, $"{RootFolder}/2-Check-Printer-Status.command", BuildStatusCommand(), executable: true);
            AddTextEntry(archive, $"{RootFolder}/3-Stop-and-Uninstall.command", BuildUninstallCommand(), executable: true);

            // 5. Persian quick-start README
            AddTextEntry(archive, $"{RootFolder}/README-FA.txt", BuildReadmeFa(serverUrl, printerName), executable: false);
        }

        return ms.ToArray();
    }

    private static void AddTextEntry(ZipArchive archive, string entryName, string content, bool executable)
    {
        var normalized = content.Replace("\r\n", "\n");
        var bytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(normalized);
        AddBytesEntry(archive, entryName, bytes, executable);
    }

    private static void AddBytesEntry(ZipArchive archive, string entryName, byte[] data, bool executable)
    {
        var entry = archive.CreateEntry(entryName, CompressionLevel.Optimal);
        entry.ExternalAttributes = executable ? UnixFileExecutable : UnixFileRegular;
        using var stream = entry.Open();
        stream.Write(data, 0, data.Length);
    }

    private static string BuildInstallSh() => """
#!/bin/bash
# One-click macOS installer for Sugarista Print Agent.
# - Finds Node.js and Python 3 even when launched from Finder (.command)
# - Creates isolated Python venv for crisp Persian thermal receipt rendering
# - Verifies or lets you pick the connected CUPS USB thermal printer
# - Registers a macOS LaunchAgent so printing works automatically after reboots
set -euo pipefail

export PATH="/opt/homebrew/bin:/usr/local/bin:/usr/bin:/bin:/usr/sbin:/sbin:$PATH"
if [ -d "$HOME/.nvm/versions/node" ]; then
  LATEST_NVM="$(ls -1d "$HOME"/.nvm/versions/node/*/bin 2>/dev/null | sort -V | tail -n 1 || true)"
  if [ -n "$LATEST_NVM" ]; then
    export PATH="$LATEST_NVM:$PATH"
  fi
fi

cd "$(dirname "$0")"
AGENT_DIR="$(pwd)"
LABEL="com.sugarista.printagent"
PLIST="$HOME/Library/LaunchAgents/$LABEL.plist"
LOG_DIR="$HOME/Library/Logs"
LOG_FILE="$LOG_DIR/SugaristaPrintAgent.log"

if [ "${1:-}" = "--uninstall" ]; then
  launchctl bootout "gui/$(id -u)/$LABEL" 2>/dev/null || true
  rm -f "$PLIST"
  echo "✓ سرویس چاپگر شوگریستا با موفقیت متوقف و حذف شد."
  echo "  (فایل لاگ در $LOG_FILE باقی ماند)"
  exit 0
fi

echo "=================================================="
echo "  نصب و راه‌اندازی ایجنت چاپگر حرارتی شوگریستا"
echo "=================================================="
echo ""

# 1) Check Node.js
if ! command -v node >/dev/null 2>&1; then
  echo "⚠ برنامه Node.js روی این مک نصب نیست."
  if command -v brew >/dev/null 2>&1; then
    echo "→ Homebrew پیدا شد؛ در حال نصب خودکار Node.js…"
    brew install node
  else
    echo ""
    echo "لطفاً ابتدا Node.js (نسخه LTS) را از آدرس زیر دانلود و نصب کنید:"
    echo "  https://nodejs.org"
    echo ""
    echo "پس از نصب Node.js، دوباره روی 1-Install-and-Start-Printer.command دابل‌کلیک کنید."
    exit 1
  fi
fi
NODE_BIN="$(command -v node)"
echo "✓ Node.js پیدا شد: $NODE_BIN ($("$NODE_BIN" -v))"

# 2) Check CUPS lp
if ! command -v lp >/dev/null 2>&1; then
  echo "✗ سیستم چاپ مک (CUPS lp) یافت نشد." >&2
  exit 1
fi

# 3) Check Python 3 & create venv
PYTHON_BIN="$(command -v python3 || true)"
if [ -z "$PYTHON_BIN" ]; then
  echo "✗ Python 3 روی این مک یافت نشد. در صورت نمایش پنجره Command Line Tools، روی Install بزنید و مجدداً اجرا کنید." >&2
  exit 1
fi

echo "→ آماده‌سازی محیط چاپ فارسی (فقط بار اول چند ثانیه زمان می‌برد)…"
if [ ! -x venv/bin/python ]; then
  "$PYTHON_BIN" -m venv venv
fi

if venv/bin/python -c "import PIL, arabic_reshaper, bidi, fontTools" >/dev/null 2>&1; then
  echo "  ✓ کتابخانه‌های چاپ فارسی از قبل آماده هستند."
else
  venv/bin/pip install --quiet --upgrade pip 2>/dev/null || true
  if ! venv/bin/pip install --quiet pillow arabic-reshaper python-bidi fonttools; then
    echo "  ✗ نصب کتابخانه‌های پایتون ناموفق بود. لطفاً اتصال اینترنت را بررسی کرده و دوباره اجرا کنید." >&2
    exit 1
  fi
  echo "  ✓ کتابخانه‌های چاپ فارسی نصب شدند."
fi

# 4) Verify or interactively select CUPS printer queue
echo "→ بررسی چاپگر متصل به مک…"
PRINTER_NAME="$("$NODE_BIN" -e "process.stdout.write(require('./config.json').printerName || '')")"

if [ -n "$PRINTER_NAME" ] && lpstat -p "$PRINTER_NAME" >/dev/null 2>&1; then
  echo "  ✓ چاپگر '$PRINTER_NAME' شناسایی شد و آماده است."
else
  echo "  ⚠ چاپگر با نام '$PRINTER_NAME' در لیست چاپگرهای مک پیدا نشد."
  PRINTER_LIST=()
  while IFS= read -r line; do
    if [ -n "$line" ]; then
      PRINTER_LIST+=("$line")
    fi
  done < <(lpstat -p 2>/dev/null | awk '{print $2}' || true)

  if [ "${#PRINTER_LIST[@]}" -gt 0 ]; then
    echo ""
    echo "  چاپگرهای نصب‌شده روی این مک:"
    idx=1
    for p in "${PRINTER_LIST[@]}"; do
      echo "    $idx) $p"
      idx=$((idx + 1))
    done
    echo ""
    if [ -t 0 ]; then
      read -r -p "  شماره چاپگر حرارتی را وارد کنید (یا Enter برای حفظ '$PRINTER_NAME'): " CHOICE || CHOICE=""
      if [[ "$CHOICE" =~ ^[0-9]+$ ]] && [ "$CHOICE" -ge 1 ] && [ "$CHOICE" -le "${#PRINTER_LIST[@]}" ]; then
        SELECTED="${PRINTER_LIST[$((CHOICE - 1))]}"
        "$NODE_BIN" -e "
          const fs = require('fs');
          const cfg = JSON.parse(fs.readFileSync('./config.json', 'utf8'));
          cfg.printerName = process.argv[1];
          fs.writeFileSync('./config.json', JSON.stringify(cfg, null, 2) + '\n', 'utf8');
        " "$SELECTED"
        PRINTER_NAME="$SELECTED"
        echo "  ✓ نام چاپگر به '$PRINTER_NAME' تغییر یافت و ذخیره شد."
      fi
    fi
  else
    echo "  ⚠ هیچ چاپگری در System Settings -> Printers & Scanners اضافه نشده است."
    echo "    چاپگر حرارتی را با کابل USB وصل کنید و از تنظیمات مک اضافه نمایید."
  fi
fi

# Ensure CUPS queue is enabled & accepting jobs if present
if [ -n "$PRINTER_NAME" ] && lpstat -p "$PRINTER_NAME" >/dev/null 2>&1; then
  cupsenable "$PRINTER_NAME" 2>/dev/null || true
  cupsaccept "$PRINTER_NAME" 2>/dev/null || true
fi

# 5) Install LaunchAgent for automatic startup at macOS login
mkdir -p "$HOME/Library/LaunchAgents" "$LOG_DIR"
NODE_DIR="$(dirname "$NODE_BIN")"
LAUNCH_PATH="$NODE_DIR:/opt/homebrew/bin:/usr/local/bin:/usr/bin:/bin:/usr/sbin:/sbin"

cat > "$PLIST" <<PLIST_EOF
<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0">
<dict>
  <key>Label</key>
  <string>$LABEL</string>
  <key>ProgramArguments</key>
  <array>
    <string>$NODE_BIN</string>
    <string>$AGENT_DIR/agent.js</string>
  </array>
  <key>WorkingDirectory</key>
  <string>$AGENT_DIR</string>
  <key>EnvironmentVariables</key>
  <dict>
    <key>PATH</key>
    <string>$LAUNCH_PATH</string>
  </dict>
  <key>RunAtLoad</key>
  <true/>
  <key>KeepAlive</key>
  <true/>
  <key>StandardOutPath</key>
  <string>$LOG_FILE</string>
  <key>StandardErrorPath</key>
  <string>$LOG_FILE</string>
</dict>
</plist>
PLIST_EOF

echo "→ فعال‌سازی سرویس پس‌زمینه چاپگر (اجرای خودکار پس از روشن شدن مک)…"
launchctl bootout "gui/$(id -u)/$LABEL" 2>/dev/null || true
launchctl bootstrap "gui/$(id -u)" "$PLIST"
launchctl kickstart -k "gui/$(id -u)/$LABEL"

sleep 1.5
echo ""
if curl -fsS http://127.0.0.1:9101/health >/dev/null 2>&1; then
  echo "=================================================="
  echo "  ✅ ایجنت چاپگر شوگریستا با موفقیت نصب و فعال شد!"
  echo "  چاپگر فعال: $PRINTER_NAME"
  echo "  از این لحظه همه دستگاه‌ها در POS مستقیم چاپ می‌کنند."
  echo "=================================================="
else
  echo "=================================================="
  echo "  ✅ سرویس نصب و اجرا شد (در حال اتصال اولیه…)"
  echo "  لاگ اجرا: $LOG_FILE"
  echo "=================================================="
fi
echo ""
echo "نکته مهم: پوشه '$AGENT_DIR' را پاک یا جابه‌جا نکنید."
""";

    private static string BuildRunSh() => """
#!/bin/bash
set -euo pipefail
export PATH="/opt/homebrew/bin:/usr/local/bin:/usr/bin:/bin:/usr/sbin:/sbin:$PATH"
cd "$(dirname "$0")"

if [ ! -x venv/bin/python ]; then
  echo "محیط پایتون هنوز آماده نیست. ابتدا 1-Install-and-Start-Printer.command را اجرا کنید." >&2
  exit 1
fi

exec node agent.js
""";

    private static string BuildInstallCommand() => """
#!/bin/bash
cd "$(dirname "$0")"
chmod +x ./install.sh ./run.sh ./*.command 2>/dev/null || true
./install.sh
EXIT_CODE=$?
echo ""
if [ "$EXIT_CODE" -ne 0 ]; then
  echo "❌ خطایی رخ داد (کد $EXIT_CODE). لطفاً پیام بالا را بررسی کنید."
fi
read -r -n 1 -p "برای بستن این پنجره هر کلیدی را بزنید… " _ || true
echo ""
""";

    private static string BuildStatusCommand() => """
#!/bin/bash
export PATH="/opt/homebrew/bin:/usr/local/bin:/usr/bin:/bin:/usr/sbin:/sbin:$PATH"
cd "$(dirname "$0")"
LABEL="com.sugarista.printagent"
LOG_FILE="$HOME/Library/Logs/SugaristaPrintAgent.log"

echo "=================================================="
echo "  وضعیت ایجنت چاپگر حرارتی شوگریستا"
echo "=================================================="
echo ""

if launchctl print "gui/$(id -u)/$LABEL" >/dev/null 2>&1; then
  echo "✓ سرویس پس‌زمینه (LaunchAgent): فعال و در حال اجرا"
else
  echo "✗ سرویس پس‌زمینه: غیرفعال است (فایل 1-Install-and-Start-Printer.command را اجرا کنید)"
fi

echo ""
echo "→ بررسی پاسخ ایجنت محلی (پورت 9101):"
if curl -fsS http://127.0.0.1:9101/health; then
  echo ""
else
  echo "  ⚠ ایجنت روی پورت 9101 پاسخ نداد."
fi

echo ""
echo "→ چاپگرهای شناخته‌شده روی این مک:"
lpstat -p 2>/dev/null || echo "  (چاپگری یافت نشد)"

if [ -f "$LOG_FILE" ]; then
  echo ""
  echo "→ آخرین لاگ‌های ایجنت:"
  tail -n 20 "$LOG_FILE"
fi

echo ""
read -r -n 1 -p "برای بستن این پنجره هر کلیدی را بزنید… " _ || true
echo ""
""";

    private static string BuildUninstallCommand() => """
#!/bin/bash
cd "$(dirname "$0")"
chmod +x ./install.sh 2>/dev/null || true
./install.sh --uninstall
echo ""
read -r -n 1 -p "برای بستن این پنجره هر کلیدی را بزنید… " _ || true
echo ""
""";

    private static string BuildReadmeFa(string serverUrl, string printerName) => $"""
======================================================
  راهنمای نصب ایجنت چاپگر حرارتی شوگریستا (macOS)
======================================================

تنظیمات از پیش آماده داخل این بسته:
  • آدرس سرور: {serverUrl}
  • نام چاپگر: {printerName}
  • کلید امنیتی اتصال: به‌صورت خودکار در config.json قرار گرفته است.

مراحل نصب (فقط یک‌بار روی مک متصل به چاپگر حرارتی):
------------------------------------------------------
۱) این پوشه (Sugarista-PrintAgent) را در یک مسیر ثابت مثل
   Desktop یا Applications قرار دهید و بعداً پاک نکنید.

۲) روی فایل زیر راست‌کلیک کرده و گزینه Open (باز کردن) را بزنید:
     1-Install-and-Start-Printer.command
   (در macOS بار اول به دلیل امنیت سیستم، راست‌کلیک -> Open لازم است.)

۳) صبر کنید تا پیام سبز «ایجنت چاپگر شوگریستا با موفقیت نصب و فعال شد»
   نمایش داده شود (حدود ۱۵ تا ۲۰ ثانیه).
   اگر نام چاپگر روی مک شما متفاوت بود، خود برنامه لیست چاپگرها را
   نشان می‌دهد تا با وارد کردن یک عدد آن را انتخاب کنید.

۴) تمام! از این لحظه به بعد، حتی بعد از ری‌استارت کردن مک،
   سرویس چاپگر خودکار بالا می‌آید و از هر دستگاهی (لپ‌تاپ، تبلت، موبایل)
   در POS فیش مشتری و آشپزخانه بدون باز شدن صفحه چاپ مرورگر چاپ می‌شود.

فایل‌های کمکی داخل این پوشه:
  • 2-Check-Printer-Status.command : بررسی وضعیت آنلاین و دیدن لاگ‌ها
  • 3-Stop-and-Uninstall.command   : توقف و حذف سرویس از استارتاپ مک

توجه امنیتی:
  فایل config.json شامل کلید اتصال به سرور شماست؛ آن را با افراد متفرقه
  به اشتراک نگذارید.
""";
}

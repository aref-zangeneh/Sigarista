using System.IO.Compression;
using System.Text;
using System.Text.Json;
using Sugarista.Api.Services;

namespace Sugarista.Infrastructure.UnitTests.Printing;

public class PrintAgentPackageBuilderTests
{
    private static string ResolveBundleDir()
    {
        var candidate = Path.Combine(AppContext.BaseDirectory, "PrintAgentBundle");
        if (Directory.Exists(candidate))
        {
            return candidate;
        }

        // Fallback when running directly from source tree
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            var srcCandidate = Path.Combine(current.FullName, "src", "Sugarista.Api", "PrintAgentBundle");
            if (Directory.Exists(srcCandidate))
            {
                return srcCandidate;
            }
            current = current.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate PrintAgentBundle directory.");
    }

    [Fact]
    public void BuildMacOsZip_ProducesCompleteExecutableBundle_WithPreConfiguredJson()
    {
        var builder = new PrintAgentPackageBuilder(ResolveBundleDir());
        Assert.True(builder.IsBundleAvailable());

        var zipBytes = builder.BuildMacOsZip(new PrintAgentBundleRequest(
            ServerUrl: "https://sugarista.ir/",
            ApiKey: "test-secret-print-key-123",
            PrinterName: "GA-E200I",
            PollSeconds: 1));

        Assert.NotEmpty(zipBytes);

        using var ms = new MemoryStream(zipBytes);
        using var archive = new ZipArchive(ms, ZipArchiveMode.Read);

        var entryNames = archive.Entries.Select(e => e.FullName).ToHashSet(StringComparer.Ordinal);
        string[] expectedFiles =
        [
            "Sugarista-PrintAgent/agent.js",
            "Sugarista-PrintAgent/agent-helpers.cjs",
            "Sugarista-PrintAgent/render.py",
            "Sugarista-PrintAgent/qr_matrix.py",
            "Sugarista-PrintAgent/fonts/Vazirmatn-Regular.ttf",
            "Sugarista-PrintAgent/fonts/Vazirmatn-Bold.ttf",
            "Sugarista-PrintAgent/fonts/OFL.txt",
            "Sugarista-PrintAgent/config.json",
            "Sugarista-PrintAgent/install.sh",
            "Sugarista-PrintAgent/run.sh",
            "Sugarista-PrintAgent/1-Install-and-Start-Printer.command",
            "Sugarista-PrintAgent/2-Check-Printer-Status.command",
            "Sugarista-PrintAgent/3-Stop-and-Uninstall.command",
            "Sugarista-PrintAgent/README-FA.txt",
        ];

        foreach (var file in expectedFiles)
        {
            Assert.Contains(file, entryNames);
        }

        // Verify config.json contents
        var configEntry = archive.GetEntry("Sugarista-PrintAgent/config.json")!;
        using var configReader = new StreamReader(configEntry.Open(), Encoding.UTF8);
        using var configDoc = JsonDocument.Parse(configReader.ReadToEnd());
        Assert.Equal("https://sugarista.ir", configDoc.RootElement.GetProperty("serverUrl").GetString());
        Assert.Equal("test-secret-print-key-123", configDoc.RootElement.GetProperty("apiKey").GetString());
        Assert.Equal("GA-E200I", configDoc.RootElement.GetProperty("printerName").GetString());
        Assert.Equal(1, configDoc.RootElement.GetProperty("pollSeconds").GetInt32());
        Assert.Equal(9101, configDoc.RootElement.GetProperty("localPort").GetInt32());

        // Verify Unix +x executable bits and LF-only line endings on all shell / .command scripts
        string[] executableEntries =
        [
            "Sugarista-PrintAgent/install.sh",
            "Sugarista-PrintAgent/run.sh",
            "Sugarista-PrintAgent/1-Install-and-Start-Printer.command",
            "Sugarista-PrintAgent/2-Check-Printer-Status.command",
            "Sugarista-PrintAgent/3-Stop-and-Uninstall.command",
        ];

        foreach (var execName in executableEntries)
        {
            var entry = archive.GetEntry(execName)!;
            var unixMode = (entry.ExternalAttributes >> 16) & 0xFFFF;
            Assert.Equal(0x81ED, unixMode); // 0100755 (-rwxr-xr-x)

            using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
            var scriptText = reader.ReadToEnd();
            Assert.StartsWith("#!/bin/bash\n", scriptText);
            Assert.DoesNotContain("\r\n", scriptText);
        }
    }

    [Theory]
    [InlineData("GA-E200I; rm -rf /")]
    [InlineData("printer name with spaces")]
    [InlineData("$(whoami)")]
    public void SanitizePrinterName_RejectsUnsafeCharacters(string badPrinterName)
    {
        Assert.Throws<ArgumentException>(() => PrintAgentPackageBuilder.SanitizePrinterName(badPrinterName));
    }

    [Theory]
    [InlineData("ftp://sugarista.ir")]
    [InlineData("javascript:alert(1)")]
    [InlineData("not-a-url")]
    public void SanitizeServerUrl_RejectsInvalidOrigins(string badUrl)
    {
        Assert.Throws<ArgumentException>(() => PrintAgentPackageBuilder.SanitizeServerUrl(badUrl));
    }
}

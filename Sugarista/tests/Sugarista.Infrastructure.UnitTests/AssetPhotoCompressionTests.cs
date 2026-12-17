using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using SkiaSharp;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Common.Options;
using Sugarista.Infrastructure.Services;

namespace Sugarista.Infrastructure.UnitTests;

/// <summary>
/// Asset photos must go through the hardened image pipeline before being stored:
/// a large phone photo is downscaled and encoded as WebP instead of landing on
/// disk byte-for-byte.
/// </summary>
public sealed class AssetPhotoCompressionTests : IDisposable
{
    private readonly string _uploadRoot =
        Path.Combine(Path.GetTempPath(), "sgr-asset-photo-tests", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_uploadRoot))
            {
                Directory.Delete(_uploadRoot, recursive: true);
            }
        }
        catch (IOException)
        {
        }
    }

    [Fact]
    public async Task LargePhoto_IsDownscaledAndStoredAsCompactWebp()
    {
        Directory.CreateDirectory(_uploadRoot);

        var processing = new SkiaSharpImageProcessingService(Options.Create(new ImageProcessingOptions
        {
            MaxUploadBytes = 10 * 1024 * 1024,
            MaxDimension = 1280,
            WebPQuality = 80,
        }));
        var storage = new LocalFileStorageService(
            new TestHostEnvironment(_uploadRoot),
            Options.Create(new FileStorageOptions { UploadRootPath = _uploadRoot }));

        var originalBytes = CreateLargePhotoJpeg(3000, 2000);
        await using var source = new MemoryStream(originalBytes);

        var processed = await processing.ProcessAsync(source, "phone-photo.jpg", "image/jpeg");

        Assert.False(processed.IsAnimated);
        Assert.True(processed.Width <= 1280);
        Assert.True(processed.Height <= 1280);
        Assert.True(
            processed.ProcessedSizeBytes < originalBytes.Length / 2,
            $"Expected WebP output ({processed.ProcessedSizeBytes} B) to be less than half of JPEG ({originalBytes.Length} B).");

        var url = await storage.SaveAssetPhotoAsync(
            new UploadedImageFile(processed.Data, processed.FileExtension, processed.ContentType));

        Assert.StartsWith("/api/files/asset-photos/", url);
        var fileName = Path.GetFileName(url);
        Assert.EndsWith(".webp", fileName, StringComparison.OrdinalIgnoreCase);
        var savedPath = Path.Combine(_uploadRoot, "asset-photos", fileName);
        Assert.True(File.Exists(savedPath));
        Assert.Equal(processed.Data, await File.ReadAllBytesAsync(savedPath));
    }

    private static byte[] CreateLargePhotoJpeg(int width, int height)
    {
        using var bitmap = new SKBitmap(width, height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(new SKColor(232, 221, 208));

        var random = new Random(42);
        using var paint = new SKPaint { IsAntialias = true };
        for (var i = 0; i < 250; i++)
        {
            paint.Color = new SKColor(
                (byte)random.Next(20, 240),
                (byte)random.Next(20, 240),
                (byte)random.Next(20, 240),
                (byte)random.Next(120, 255));
            var left = random.Next(0, width - 200);
            var top = random.Next(0, height - 200);
            var rectWidth = random.Next(120, 500);
            var rectHeight = random.Next(120, 500);
            canvas.DrawRect(SKRect.Create(left, top, rectWidth, rectHeight), paint);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Jpeg, 95);
        return data.ToArray();
    }

    private sealed class TestHostEnvironment : IHostEnvironment
    {
        public TestHostEnvironment(string contentRootPath)
        {
            ContentRootPath = contentRootPath;
        }

        public string EnvironmentName { get; set; } = Environments.Development;

        public string ApplicationName { get; set; } = "Sugarista.Tests";

        public string ContentRootPath { get; set; }

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}

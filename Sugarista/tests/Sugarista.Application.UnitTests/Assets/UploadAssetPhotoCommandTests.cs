using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Sugarista.Application.Assets.UploadAssetPhoto;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Common.Options;
using Sugarista.Domain.Entities;
using Sugarista.Infrastructure.Data;

namespace Sugarista.Application.UnitTests.Assets;

public sealed class UploadAssetPhotoCommandTests : IDisposable
{
    private readonly string _databaseName = $"sugarista-asset-tests-{Guid.NewGuid():N}";
    private readonly InMemoryDatabaseRoot _root = new();

    private ApplicationDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(_databaseName, _root)
            .Options;

        return new ApplicationDbContext(options);
    }

    public void Dispose()
    {
        using var context = CreateContext();
        context.Database.EnsureDeleted();
    }

    [Fact]
    public async Task UploadPhoto_CompressesThroughImagePipeline_BeforeSavingFile()
    {
        using var context = CreateContext();
        var asset = new CafeAsset(
            "اسپرسوساز", "Espresso Machine", "تجهیزات برقی", null, "بار",
            null, 10_000_000, 1, null, null);
        context.CafeAssets.Add(asset);
        await context.SaveChangesAsync();

        var originalBytes = new byte[] { 1, 2, 3, 4 };
        var processedBytes = new byte[] { 9, 8, 7 };
        var processor = new FakeImageProcessingService(processedBytes);
        var storage = new FakeFileStorageService();

        var handler = new UploadAssetPhotoCommandHandler(context, storage, processor);
        await using var source = new MemoryStream(originalBytes);
        var result = await handler.Handle(
            new UploadAssetPhotoCommand(
                asset.Id,
                new StoredFileUpload(source, "raw-photo.png", "image/png", originalBytes.Length),
                "عکس اصلی"),
            CancellationToken.None);

        Assert.Equal(1, processor.Calls);
        Assert.Equal("raw-photo.png", processor.LastFileName);
        Assert.NotNull(storage.Saved);
        Assert.Equal(processedBytes, storage.Saved!.Data);
        Assert.Equal(".webp", storage.Saved.FileExtension);
        Assert.Equal("image/webp", storage.Saved.ContentType);
        Assert.Equal("/api/files/asset-photos/compressed.webp", result.ImageUrl);
        Assert.True(result.IsPrimary);
    }

    private sealed class FakeImageProcessingService : IImageProcessingService
    {
        private readonly byte[] _processedBytes;

        public FakeImageProcessingService(byte[] processedBytes)
        {
            _processedBytes = processedBytes;
        }

        public int Calls { get; private set; }

        public string? LastFileName { get; private set; }

        public Task<ProcessedImage> ProcessAsync(
            Stream content,
            string fileName,
            string contentType,
            CancellationToken cancellationToken = default)
        {
            Calls++;
            LastFileName = fileName;
            return Task.FromResult(new ProcessedImage(
                _processedBytes,
                ".webp",
                "image/webp",
                1280,
                960,
                "WebP",
                IsAnimated: false,
                OriginalSizeBytes: 1_000_000,
                ProcessedSizeBytes: _processedBytes.Length));
        }
    }

    private sealed class FakeFileStorageService : IFileStorageService
    {
        public UploadedImageFile? Saved { get; private set; }

        public Task<string> SaveInventoryDocumentAsync(
            StoredFileUpload file,
            CancellationToken cancellationToken) =>
            Task.FromResult("/api/admin/uploads/inventory-documents/fake.jpg");

        public Task<string> SaveProcessedInventoryDocumentAsync(
            UploadedImageFile image,
            CancellationToken cancellationToken = default) =>
            Task.FromResult("/api/admin/uploads/inventory-documents/fake.webp");

        public bool TryOpenInventoryDocument(string fileName, out Stream? stream, out string contentType)
        {
            stream = null;
            contentType = "image/webp";
            return false;
        }

        public Task<string> SaveAssetPhotoAsync(
            UploadedImageFile image,
            CancellationToken cancellationToken = default)
        {
            Saved = image;
            return Task.FromResult("/api/files/asset-photos/compressed.webp");
        }

        public Task DeleteAssetPhotoAsync(
            string imageUrl,
            CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }
}

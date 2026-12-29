using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using System.Security.Cryptography;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Common.Options;

namespace Sugarista.Infrastructure.Services;

public class LocalFileStorageService : IFileStorageService, IExportFileStore
{
    private static readonly HashSet<string> AllowedContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg",
        "image/png",
        "image/webp",
        "image/gif",
    };

    private static readonly HashSet<string> AllowedImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".gif",
    };

    private readonly string _uploadRootPath;
    private readonly string _privateRootPath;
    private readonly int _maxInventoryDocumentBytes;

    public LocalFileStorageService(IHostEnvironment environment, IOptions<FileStorageOptions> options)
    {
        var configuredRoot = options.Value.UploadRootPath;
        _uploadRootPath = Path.IsPathRooted(configuredRoot)
            ? configuredRoot
            : Path.Combine(environment.ContentRootPath, configuredRoot);
        _privateRootPath = Path.Combine(environment.ContentRootPath, "App_Data", "private");
        _maxInventoryDocumentBytes = options.Value.MaxInventoryDocumentBytes;
    }

    public async Task<string> SaveInventoryDocumentAsync(StoredFileUpload file, CancellationToken cancellationToken)
    {
        if (file.Length <= 0)
        {
            throw new InvalidOperationException("Uploaded file is empty.");
        }

        if (file.Length > _maxInventoryDocumentBytes)
        {
            throw new InvalidOperationException("Uploaded file exceeds the maximum allowed size.");
        }

        if (!AllowedContentTypes.Contains(file.ContentType))
        {
            throw new InvalidOperationException("Only image files (JPEG, PNG, WebP, GIF) are allowed.");
        }

        var extension = Path.GetExtension(file.FileName);
        if (string.IsNullOrWhiteSpace(extension))
        {
            extension = file.ContentType switch
            {
                "image/jpeg" => ".jpg",
                "image/png" => ".png",
                "image/webp" => ".webp",
                "image/gif" => ".gif",
                _ => ".img",
            };
        }

        extension = extension.ToLowerInvariant();
        if (!AllowedImageExtensions.Contains(extension))
        {
            throw new InvalidOperationException("Unsupported file extension.");
        }

        var directory = Path.Combine(_privateRootPath, "inventory-documents");
        Directory.CreateDirectory(directory);

        var fileName = $"{Guid.NewGuid():N}{extension}";
        var fullPath = Path.Combine(directory, fileName);

        await using var output = File.Create(fullPath);
        await file.Content.CopyToAsync(output, cancellationToken);

        return $"/api/admin/uploads/inventory-documents/{fileName}";
    }

    public async Task<string> SaveProcessedInventoryDocumentAsync(
        UploadedImageFile image,
        CancellationToken cancellationToken = default)
    {
        if (image.Data is not { Length: > 0 })
        {
            throw new InvalidOperationException("فایل تصویر خالی است.");
        }

        var extension = Path.GetExtension(image.FileExtension ?? string.Empty).ToLowerInvariant();
        if (!AllowedImageExtensions.Contains(extension))
        {
            extension = image.ContentType switch
            {
                "image/jpeg" => ".jpg",
                "image/png" => ".png",
                "image/webp" => ".webp",
                "image/gif" => ".gif",
                _ => throw new InvalidOperationException("فقط تصاویر JPEG، PNG، WebP و GIF پذیرفته می‌شوند."),
            };
        }

        var directory = Path.Combine(_privateRootPath, "inventory-documents");
        Directory.CreateDirectory(directory);

        var fileName = $"{Guid.NewGuid():N}{extension}";
        var fullPath = Path.Combine(directory, fileName);

        await File.WriteAllBytesAsync(fullPath, image.Data, cancellationToken);

        return $"/api/admin/uploads/inventory-documents/{fileName}";
    }

    public bool TryOpenInventoryDocument(string fileName, out Stream? stream, out string contentType)
    {
        stream = null;
        contentType = "application/octet-stream";

        if (string.IsNullOrWhiteSpace(fileName))
        {
            return false;
        }

        var safeName = Path.GetFileName(fileName);
        if (!string.Equals(safeName, fileName, StringComparison.Ordinal) ||
            safeName.Contains("..", StringComparison.Ordinal))
        {
            return false;
        }

        var extension = Path.GetExtension(safeName).ToLowerInvariant();
        if (!AllowedImageExtensions.Contains(extension))
        {
            return false;
        }

        contentType = extension switch
        {
            ".jpg" or ".jpeg" => "image/jpeg",
            ".png" => "image/png",
            ".webp" => "image/webp",
            ".gif" => "image/gif",
            _ => "application/octet-stream",
        };

        var candidateDirectories = new[]
        {
            Path.Combine(_privateRootPath, "inventory-documents"),
            Path.Combine(_uploadRootPath, "inventory-documents"),
        };

        foreach (var dir in candidateDirectories)
        {
            var normalizedRoot = EnsureTrailingSeparator(Path.GetFullPath(dir));
            var fullPath = Path.GetFullPath(Path.Combine(dir, safeName));
            if (!fullPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (File.Exists(fullPath))
            {
                stream = File.OpenRead(fullPath);
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Saves an already validated/processed asset photo into uploads/asset-photos.
    /// Callers must run the image through IImageProcessingService first; this
    /// method only checks the output extension so the stored bytes are always a
    /// raster image format produced by the pipeline.
    /// </summary>
    public async Task<string> SaveAssetPhotoAsync(UploadedImageFile image, CancellationToken cancellationToken = default)
    {
        if (image.Data is not { Length: > 0 })
        {
            throw new InvalidOperationException("فایل تصویر خالی است.");
        }

        var extension = Path.GetExtension(image.FileExtension ?? string.Empty).ToLowerInvariant();
        if (!AllowedImageExtensions.Contains(extension))
        {
            extension = image.ContentType switch
            {
                "image/jpeg" => ".jpg",
                "image/png" => ".png",
                "image/webp" => ".webp",
                "image/gif" => ".gif",
                _ => throw new InvalidOperationException("فقط تصاویر JPEG، PNG، WebP و GIF پذیرفته می‌شوند."),
            };
        }

        var directory = Path.Combine(_uploadRootPath, "asset-photos");
        Directory.CreateDirectory(directory);

        var fileName = $"{Guid.NewGuid():N}{extension}";
        var fullPath = Path.Combine(directory, fileName);

        await File.WriteAllBytesAsync(fullPath, image.Data, cancellationToken);

        return $"/api/files/asset-photos/{fileName}";
    }

    /// <summary>Deletes a stored asset photo file. Ignores URLs that do not belong to the asset gallery.</summary>
    public Task DeleteAssetPhotoAsync(string imageUrl, CancellationToken cancellationToken = default)
    {
        const string prefix = "/api/files/asset-photos/";

        if (string.IsNullOrWhiteSpace(imageUrl) ||
            !imageUrl.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
        {
            return Task.CompletedTask;
        }

        var fileName = Path.GetFileName(imageUrl[prefix.Length..]);

        if (string.IsNullOrWhiteSpace(fileName))
        {
            return Task.CompletedTask;
        }

        var directory = EnsureTrailingSeparator(Path.GetFullPath(Path.Combine(_uploadRootPath, "asset-photos")));
        var fullPath = Path.GetFullPath(Path.Combine(_uploadRootPath, "asset-photos", fileName));

        if (!fullPath.StartsWith(directory, StringComparison.OrdinalIgnoreCase))
        {
            return Task.CompletedTask;
        }

        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }

        return Task.CompletedTask;
    }

    public async Task<string> SaveAsync(string fileName, byte[] content, CancellationToken cancellationToken = default)
    {
        if (content is { Length: <= 0 })
        {
            throw new InvalidOperationException("Export file content is empty.");
        }

        var directory = Path.Combine(_privateRootPath, "exports");
        Directory.CreateDirectory(directory);

        var baseName = Path.GetFileNameWithoutExtension(fileName);
        var ext = Path.GetExtension(fileName);
        var safeName = $"{baseName}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(16))}{ext}";
        var fullPath = Path.Combine(directory, safeName);

        await File.WriteAllBytesAsync(fullPath, content, cancellationToken);
        return fullPath;
    }

    public Stream OpenRead(string storagePath)
    {
        var fullPath = ResolveSafePath(storagePath);
        return File.OpenRead(fullPath);
    }

    public void Delete(string storagePath)
    {
        var fullPath = ResolveSafePath(storagePath);
        if (File.Exists(fullPath))
        {
            File.Delete(fullPath);
        }
    }

    private string ResolveSafePath(string storagePath)
    {
        if (string.IsNullOrWhiteSpace(storagePath))
        {
            throw new ArgumentException("Export storage path is empty.");
        }

        var privateExportsRoot = EnsureTrailingSeparator(Path.GetFullPath(Path.Combine(_privateRootPath, "exports")));
        var legacyExportsRoot = EnsureTrailingSeparator(Path.GetFullPath(Path.Combine(_uploadRootPath, "exports")));

        var fullPath = Path.IsPathRooted(storagePath)
            ? storagePath
            : Path.Combine(_privateRootPath, storagePath);

        var normalized = Path.GetFullPath(fullPath);

        if (normalized.StartsWith(privateExportsRoot, StringComparison.OrdinalIgnoreCase) ||
            normalized.StartsWith(legacyExportsRoot, StringComparison.OrdinalIgnoreCase))
        {
            return normalized;
        }

        // Legacy relative path fallback ("exports/file.xlsx")
        if (!Path.IsPathRooted(storagePath))
        {
            var legacyRelative = Path.GetFullPath(Path.Combine(_uploadRootPath, storagePath));
            if (legacyRelative.StartsWith(legacyExportsRoot, StringComparison.OrdinalIgnoreCase))
            {
                return legacyRelative;
            }
        }

        throw new InvalidOperationException("Export storage path escapes the exports directory.");
    }

    private static string EnsureTrailingSeparator(string path) =>
        path.EndsWith(Path.DirectorySeparatorChar)
            ? path
            : path + Path.DirectorySeparatorChar;
}

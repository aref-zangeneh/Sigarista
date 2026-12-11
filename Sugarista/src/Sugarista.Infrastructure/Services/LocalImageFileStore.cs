using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Application.Common.MultiTenancy;
using Sugarista.Application.Common.Options;

namespace Sugarista.Infrastructure.Services;

/// <summary>
/// Disk-backed store for processed site images.
/// For PlatformOwner (Sugarista), keeps <c>uploads/images</c> (<c>/api/files/images/{name}</c>)
/// untouched so 100% of existing URLs keep working.
/// For Standard tenants, isolates images under <c>uploads/tenants/{slug}/images</c>
/// (<c>/api/files/tenants/{slug}/images/{name}</c>).
/// </summary>
public class LocalImageFileStore : IImageFileStore
{
    private const string Bucket = "images";

    private readonly string _uploadRootPath;
    private readonly ITenantContext? _tenantContext;

    public LocalImageFileStore(
        IHostEnvironment environment,
        IOptions<FileStorageOptions> options,
        ITenantContext? tenantContext = null)
    {
        var configuredRoot = options.Value.UploadRootPath;
        _uploadRootPath = Path.IsPathRooted(configuredRoot)
            ? configuredRoot
            : Path.Combine(environment.ContentRootPath, configuredRoot);
        _tenantContext = tenantContext;
    }

    private (string DirectoryPath, string UrlPrefix) ResolveTenantImageScope()
    {
        if (_tenantContext is { IsPlatformOwner: false })
        {
            var slug = _tenantContext.Current.Slug;
            return (
                Path.Combine(_uploadRootPath, "tenants", slug, Bucket),
                $"/api/files/tenants/{slug}/{Bucket}/");
        }

        return (
            Path.Combine(_uploadRootPath, Bucket),
            $"/api/files/{Bucket}/");
    }

    public async Task<string> SaveImageAsync(UploadedImageFile image, CancellationToken cancellationToken = default)
    {
        var (directory, urlPrefix) = ResolveTenantImageScope();
        Directory.CreateDirectory(directory);

        var fileName = $"{Guid.NewGuid():N}{image.FileExtension}";
        var fullPath = Path.GetFullPath(Path.Combine(directory, fileName));

        await File.WriteAllBytesAsync(fullPath, image.Data, cancellationToken);

        return $"{urlPrefix}{fileName}";
    }

    public async Task DeleteImageAsync(IEnumerable<string> imageUrls, CancellationToken cancellationToken = default)
    {
        var (rawDirectory, urlPrefix) = ResolveTenantImageScope();
        var directory = Path.GetFullPath(rawDirectory);

        foreach (var url in imageUrls)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (string.IsNullOrWhiteSpace(url))
            {
                continue;
            }

            var path = url.Trim();
            if (Uri.TryCreate(path, UriKind.Absolute, out var absoluteUri))
            {
                path = absoluteUri.AbsolutePath;
            }

            if (!path.StartsWith(urlPrefix, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var fileName = Path.GetFileName(path[urlPrefix.Length..]);
            if (string.IsNullOrWhiteSpace(fileName))
            {
                continue;
            }

            var fullPath = Path.GetFullPath(Path.Combine(directory, fileName));
            if (!fullPath.StartsWith(directory, StringComparison.OrdinalIgnoreCase))
            {
                continue; // path traversal guard — never touch anything outside tenant images/
            }

            if (File.Exists(fullPath))
            {
                File.Delete(fullPath);
            }

            await Task.CompletedTask;
        }
    }
}

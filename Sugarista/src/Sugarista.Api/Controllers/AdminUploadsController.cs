using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Sugarista.Api.Authorization;
using Sugarista.Application.Common.Extensions;
using Sugarista.Application.Common.Interfaces;
using Sugarista.Domain.Constants;
using Sugarista.Infrastructure.Services;

namespace Sugarista.Api.Controllers;

[Authorize]
[Route("api/admin/uploads")]
[EnableRateLimiting("uploads")]
public class AdminUploadsController : ApiControllerBase
{
    [HttpPost("inventory-documents")]
    [RequireAnyPermission(
        AdminPermissions.Uploads.Create,
        AdminPermissions.InventoryPurchases.Create)]
    [RequestSizeLimit(5 * 1024 * 1024)]
    public async Task<ActionResult<UploadedFileDto>> UploadInventoryDocument(
        IFormFile file,
        [FromServices] IImageProcessingService imageProcessing,
        [FromServices] IFileStorageService fileStorage,
        CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            ModelState.AddModelError("file", "تصویری برای سند خرید انتخاب نشده است.");
            return ValidationProblem();
        }

        try
        {
            await using var stream = file.OpenReadStream();
            var processed = await imageProcessing.ProcessAsync(
                stream, file.FileName, file.ContentType, cancellationToken);
            var url = await fileStorage.SaveProcessedInventoryDocumentAsync(
                new UploadedImageFile(processed.Data, processed.FileExtension, processed.ContentType),
                cancellationToken);
            return Ok(new UploadedFileDto(url));
        }
        catch (InvalidImageContentException exception)
        {
            ModelState.AddModelError("file", exception.Message);
            return ValidationProblem();
        }
    }

    /// <summary>
    /// Authenticated download/preview for private inventory purchase documents.
    /// Also serves legacy <c>/api/files/inventory-documents/{fileName}</c> URLs
    /// for existing production records while blocking anonymous access.
    /// </summary>
    [HttpGet("inventory-documents/{fileName}")]
    [HttpGet("/api/files/inventory-documents/{fileName}")]
    [RequireAnyPermission(
        AdminPermissions.Uploads.Create,
        AdminPermissions.InventoryPurchases.View,
        AdminPermissions.InventoryPurchases.Create,
        AdminPermissions.Inventory.View)]
    public IActionResult GetInventoryDocument(
        string fileName,
        [FromServices] IFileStorageService fileStorage)
    {
        if (!fileStorage.TryOpenInventoryDocument(fileName, out var stream, out var contentType) || stream is null)
        {
            return NotFound();
        }

        Response.Headers.CacheControl = "private, max-age=3600";
        return File(stream, contentType);
    }

    /// <summary>
    /// Centralized, hardened image upload (تصاویر سایت): decoder-validated
    /// content, metadata stripped, auto-compressed to WebP — animated images
    /// pass through untouched. Used by menu items, galleries and every other
    /// place the site shows a picture.
    /// </summary>
    [HttpPost("images")]
    [RequireAnyPermission(
        AdminPermissions.Uploads.Create,
        AdminPermissions.Incidents.Create,
        AdminPermissions.Incidents.Update,
        AdminPermissions.MenuItems.Create,
        AdminPermissions.MenuItems.Update,
        AdminPermissions.Categories.Create,
        AdminPermissions.Categories.Update,
        AdminPermissions.Blog.Create,
        AdminPermissions.Blog.Update,
        AdminPermissions.Recipes.Create,
        AdminPermissions.Recipes.Update,
        AdminPermissions.SiteSettings.Update)]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<ActionResult<UploadedImageResult>> UploadImage(
        IFormFile file,
        [FromServices] IImageProcessingService imageProcessing,
        [FromServices] IImageFileStore imageStore,
        [FromServices] IPublicOriginProvider publicOriginProvider,
        CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            ModelState.AddModelError("file", "تصویری برای آپلود انتخاب نشده است.");
            return ValidationProblem();
        }

        try
        {
            await using var stream = file.OpenReadStream();

            var processed = await imageProcessing.ProcessAsync(
                stream, file.FileName, file.ContentType, cancellationToken);

            var rawUrl = await imageStore.SaveImageAsync(
                new UploadedImageFile(processed.Data, processed.FileExtension, processed.ContentType),
                cancellationToken);

            var url = ImageUrlNormalizer.Normalize(rawUrl, publicOriginProvider.PublicOrigin) ?? rawUrl;

            return Ok(new UploadedImageResult(
                url,
                processed.Width,
                processed.Height,
                processed.ProcessedSizeBytes,
                processed.OriginalSizeBytes,
                processed.FormatName,
                processed.IsAnimated));
        }
        catch (InvalidImageContentException exception)
        {
            ModelState.AddModelError("file", exception.Message);
            return ValidationProblem();
        }
    }
}

public record UploadedFileDto(string Url);

public record UploadedImageResult(
    string Url,
    int Width,
    int Height,
    long SizeBytes,
    long OriginalSizeBytes,
    string Format,
    bool IsAnimated);

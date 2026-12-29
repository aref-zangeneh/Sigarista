namespace Sugarista.Application.Common.Interfaces;

public record StoredFileUpload(Stream Content, string FileName, string ContentType, long Length);

public interface IFileStorageService
{
    Task<string> SaveInventoryDocumentAsync(StoredFileUpload file, CancellationToken cancellationToken);

    /// <summary>
    /// Saves a decoder-validated, metadata-stripped inventory document image inside
    /// private storage (outside public static files) and returns an authenticated URL.
    /// </summary>
    Task<string> SaveProcessedInventoryDocumentAsync(UploadedImageFile image, CancellationToken cancellationToken = default);

    /// <summary>
    /// Opens a stored inventory document from private storage (falling back to legacy
    /// uploads/inventory-documents for existing production records) with strict traversal protection.
    /// </summary>
    bool TryOpenInventoryDocument(string fileName, out Stream? stream, out string contentType);

    Task<string> SaveAssetPhotoAsync(UploadedImageFile image, CancellationToken cancellationToken = default);

    /// <summary>Removes a previously stored asset photo from disk (safe no-op for foreign URLs).</summary>
    Task DeleteAssetPhotoAsync(string imageUrl, CancellationToken cancellationToken = default);
}

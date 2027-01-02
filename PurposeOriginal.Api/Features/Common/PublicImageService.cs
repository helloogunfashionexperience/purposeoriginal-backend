using System.ComponentModel.DataAnnotations;
using ImageMagick;
using PurposeOriginal.Api.Domain.Common;
using PurposeOriginal.Api.Infrastructure.Storage;

namespace PurposeOriginal.Api.Features.Common;

/// <summary>A public image as the site needs it: draw <c>Url</c>; reserve <c>Width</c> × <c>Height</c> to avoid layout jumps.</summary>
public sealed record ImageResponse(string Url, int Width, int Height);

/// <summary>Staff upload one image per request (multipart, field <c>file</c>): JPG, PNG or HEIC up to 10 MB.</summary>
public sealed record ImageUploadRequest
{
    [Required] public required IFormFile File { get; init; }
}

/// <summary>
/// Staff uploads of public images. Each photo is cleaned like the model photos (upright, all metadata including GPS
/// removed, HEIC to JPEG, re-encoded), shrunk to a web size, and stored under a fresh random key.
/// </summary>
public sealed class PublicImageService(IPublicFileStorage storage, ILogger<PublicImageService> logger)
{
    public const long MaxBytes = 10 * 1024 * 1024;
    public const long MaxRequestBytes = 11 * 1024 * 1024;

    /// <summary>Longest side in pixels, by use.</summary>
    public const int LargeSide = 2400;   // covers, gallery, update images
    public const int PortraitSide = 1200;   // people's photos
    public const int LogoSide = 800;

    public ImageResponse? ToResponse(StoredImage? image) =>
        image is null ? null : new ImageResponse(storage.UrlFor(image.Key).ToString(), image.Width, image.Height);

    /// <summary>Checks, cleans and stores an image under <paramref name="folder"/>. 413 too big, 415 not a readable photo.</summary>
    public async Task<ServiceResult<StoredImage>> SaveAsync(IFormFile file, string folder, int maxSide, CancellationToken ct = default)
    {
        if (file.Length <= 0) return ServiceError.Validation("file", "Choose an image to upload.");
        if (file.Length > MaxBytes) return ServiceError.PayloadTooLarge("Images can be up to 10 MB.");

        await using var content = file.OpenReadStream();
        var header = new byte[FileTypeDetector.HeaderLength];
        var read = await content.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, ct);
        content.Position = 0;
        var type = FileTypeDetector.Detect(header.AsSpan(0, read));
        if (type is not (DetectedFileType.Jpeg or DetectedFileType.Png or DetectedFileType.Heic))
            return ServiceError.UnsupportedMediaType("Images must be JPG, PNG or HEIC.");

        PhotoProcessor.ProcessedPhoto photo;
        try
        {
            photo = await PhotoProcessor.ProcessAsync(content, type.Value, maxSide, ct);
        }
        catch (MagickException ex)
        {
            logger.LogInformation(ex, "Rejected an unreadable image upload.");
            return ServiceError.UnsupportedMediaType("We couldn't read this image. Try another file.");
        }

        await using (photo.Output)
        {
            var image = new StoredImage
            {
                Key = $"{folder}/{Guid.CreateVersion7():N}{photo.StoredAs.Extension()}",
                ContentType = photo.StoredAs.ContentType(),
                Width = photo.Width,
                Height = photo.Height,
            };
            await storage.SaveAsync(image.Key, photo.Output, image.ContentType, ct);
            return image;
        }
    }

    /// <summary>
    /// Stores a new image, lets <paramref name="assign"/> put it on the entity, saves, then deletes the old file.
    /// If saving fails, the new file is deleted and the old one kept: the row never points at a missing file.
    /// </summary>
    public async Task<ServiceResult<StoredImage>> ReplaceAsync(
        IFormFile file, string folder, int maxSide, StoredImage? current, Action<StoredImage> assign, Func<Task> save,
        CancellationToken ct = default)
    {
        var saved = await SaveAsync(file, folder, maxSide, ct);
        if (!saved.IsSuccess) return saved;

        assign(saved.Value!);
        try
        {
            await save();
        }
        catch
        {
            await DeleteQuietlyAsync(saved.Value);
            throw;
        }
        await DeleteQuietlyAsync(current);
        return saved;
    }

    /// <summary>Deletes a file that is no longer used. A failure is logged, not thrown: the row change already happened.</summary>
    public async Task DeleteQuietlyAsync(StoredImage? image)
    {
        if (image is null) return;
        try
        {
            await storage.DeleteAsync(image.Key);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Couldn't delete public image {Key}; it is no longer used.", image.Key);
        }
    }

    public async Task DeleteQuietlyAsync(IEnumerable<StoredImage?> images)
    {
        foreach (var image in images) await DeleteQuietlyAsync(image);
    }
}

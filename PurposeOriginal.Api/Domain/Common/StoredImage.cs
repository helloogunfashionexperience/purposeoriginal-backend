namespace PurposeOriginal.Api.Domain.Common;

/// <summary>
/// A public image (logo, photo, cover) in the public bucket. Stored on its owner's row; the owner deletes the file
/// when the image is replaced or removed.
/// </summary>
public sealed class StoredImage
{
    public string Key { get; set; } = "";           // path in the public bucket, e.g. ofe/{eventId}/people/{id}.jpg
    public string ContentType { get; set; } = "";   // image/jpeg or image/png
    public int Width { get; set; }
    public int Height { get; set; }
}

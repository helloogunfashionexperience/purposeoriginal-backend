using ImageMagick;

namespace PurposeOriginal.Api.Infrastructure.Storage;

/// <summary>
/// Cleans an uploaded photo before it is stored: rotates it upright, removes all metadata (EXIF, including GPS
/// location), converts HEIC to JPEG, and re-encodes it (which also drops anything hidden after the image data).
/// JPEG and HEIC become JPEG at high quality; PNG stays PNG (lossless).
/// </summary>
public static class PhotoProcessor
{
    public const uint JpegQuality = 92;
    private const uint MaxSide = 12_000;           // a 50-megapixel phone photo is about 8,200 px wide

    // Only two photos are processed at once, so a burst of uploads can't exhaust the server's CPU and memory.
    private static readonly SemaphoreSlim Gate = new(2);

    static PhotoProcessor()
    {
        // Refuse "decompression bombs": tiny files that claim to be enormous images.
        ResourceLimits.Width = MaxSide;
        ResourceLimits.Height = MaxSide;
    }

    /// <exception cref="MagickException">The bytes aren't a readable image of the stated type.</exception>
    public static async Task<(MemoryStream Output, DetectedFileType StoredAs)> ProcessAsync(Stream input, DetectedFileType type, CancellationToken ct)
    {
        var photo = await ProcessAsync(input, type, maxSide: null, ct);
        return (photo.Output, photo.StoredAs);
    }

    public sealed record ProcessedPhoto(MemoryStream Output, DetectedFileType StoredAs, int Width, int Height);

    /// <summary>As above, and shrinks the photo so its longer side is at most <paramref name="maxSide"/> pixels (never enlarges).</summary>
    /// <exception cref="MagickException">The bytes aren't a readable image of the stated type.</exception>
    public static async Task<ProcessedPhoto> ProcessAsync(Stream input, DetectedFileType type, int? maxSide, CancellationToken ct)
    {
        await Gate.WaitAsync(ct);
        try
        {
            // The format is set explicitly from the detected type, so ImageMagick never guesses (and never runs
            // one of its scriptable formats on a disguised file).
            var settings = new MagickReadSettings
            {
                Format = type switch
                {
                    DetectedFileType.Jpeg => MagickFormat.Jpeg,
                    DetectedFileType.Png => MagickFormat.Png,
                    DetectedFileType.Heic => MagickFormat.Heic,
                    _ => throw new ArgumentOutOfRangeException(nameof(type), "Not a photo type."),
                },
            };

            using var image = new MagickImage(input, settings);
            image.AutoOrient();                      // apply the camera's rotation before the EXIF that holds it is removed
            if (image.GetColorProfile() is not null)
                image.TransformColorSpace(ColorProfiles.SRGB);   // keep colours right once the profile is stripped
            image.Strip();                           // all metadata: EXIF (GPS, camera, dates), XMP, comments, profiles
            if (maxSide is { } side)
                image.Resize(new MagickGeometry((uint)side, (uint)side) { Greater = true });   // keeps the aspect ratio

            var storedAs = type == DetectedFileType.Png ? DetectedFileType.Png : DetectedFileType.Jpeg;
            var output = new MemoryStream();
            if (storedAs == DetectedFileType.Jpeg)
            {
                image.Quality = JpegQuality;
                await image.WriteAsync(output, MagickFormat.Jpeg, ct);
            }
            else
            {
                await image.WriteAsync(output, MagickFormat.Png, ct);
            }
            output.Position = 0;
            return new ProcessedPhoto(output, storedAs, (int)image.Width, (int)image.Height);
        }
        finally
        {
            Gate.Release();
        }
    }
}

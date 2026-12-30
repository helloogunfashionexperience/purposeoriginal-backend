using System.Text;

namespace PurposeOriginal.Api.Infrastructure.Storage;

public enum DetectedFileType { Jpeg, Png, Heic, Mp4, QuickTime }

/// <summary>
/// Works out a file's real type from its first bytes, ignoring its name and the browser's content type
/// (a renamed .exe stays an .exe; HEIC files often arrive with an empty type).
/// </summary>
public static class FileTypeDetector
{
    public const int HeaderLength = 32;

    private static readonly HashSet<string> HeicBrands = ["heic", "heix", "hevc", "hevx", "heim", "heis", "hevm", "hevs", "mif1", "msf1"];
    private static readonly HashSet<string> Mp4Brands = ["isom", "iso2", "iso3", "iso4", "iso5", "iso6", "mp41", "mp42", "avc1", "M4V ", "mmp4", "dash", "MSNV"];
    private static readonly HashSet<string> QuickTimeAtoms = ["moov", "mdat", "wide", "free", "skip", "pnot"];

    public static DetectedFileType? Detect(ReadOnlySpan<byte> header)
    {
        if (header.Length >= 3 && header[0] == 0xFF && header[1] == 0xD8 && header[2] == 0xFF)
            return DetectedFileType.Jpeg;
        if (header.Length >= 8 && header[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
            return DetectedFileType.Png;
        if (header.Length < 12)
            return null;

        // ISO base media files (HEIC, MP4, MOV): a box size, then the box type at offset 4.
        var boxType = Encoding.ASCII.GetString(header[4..8]);
        if (boxType == "ftyp")
        {
            var brand = Encoding.ASCII.GetString(header[8..12]);
            if (HeicBrands.Contains(brand)) return DetectedFileType.Heic;
            if (brand == "qt  ") return DetectedFileType.QuickTime;
            if (Mp4Brands.Contains(brand)) return DetectedFileType.Mp4;
            return null;
        }
        // Older QuickTime files start straight with a movie atom.
        return QuickTimeAtoms.Contains(boxType) ? DetectedFileType.QuickTime : null;
    }

    public static string ContentType(this DetectedFileType type) => type switch
    {
        DetectedFileType.Jpeg => "image/jpeg",
        DetectedFileType.Png => "image/png",
        DetectedFileType.Heic => "image/heic",
        DetectedFileType.Mp4 => "video/mp4",
        DetectedFileType.QuickTime => "video/quicktime",
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };

    public static string Extension(this DetectedFileType type) => type switch
    {
        DetectedFileType.Jpeg => ".jpg",
        DetectedFileType.Png => ".png",
        DetectedFileType.Heic => ".heic",
        DetectedFileType.Mp4 => ".mp4",
        DetectedFileType.QuickTime => ".mov",
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };
}

using ImageMagick;

namespace PurposeOriginal.Api.Tests.Unit;

/// <summary>
/// iPhones upload HEIC. This build of ImageMagick can read it but can't write it, so the upload tests can't make a
/// HEIC sample; this at least proves the decoder ships on every platform the tests run on (Windows and Linux CI).
/// </summary>
public class ImageSupportTests
{
    [Theory]
    [InlineData(MagickFormat.Heic)]
    [InlineData(MagickFormat.Jpeg)]
    [InlineData(MagickFormat.Png)]
    public void The_photo_formats_we_accept_can_be_read(MagickFormat format)
    {
        var info = MagickFormatInfo.Create(format);

        Assert.NotNull(info);
        Assert.True(info.SupportsReading, $"{format} can't be read by this ImageMagick build.");
    }
}

using System.Net;
using System.Net.Http.Headers;
using ImageMagick;

namespace PurposeOriginal.Api.Tests.Infrastructure;

/// <summary>Sample uploads and a valid model application for the model call tests.</summary>
public static class ModelTestData
{
    /// <summary>Lagos, as a phone would record it.</summary>
    public const double Latitude = 6.5244, Longitude = 3.3792;

    /// <summary>A small JPEG carrying GPS location, a camera model and a "rotate 90°" orientation.</summary>
    public static byte[] JpegWithLocation(int width = 64, int height = 32)
    {
        using var image = new MagickImage(MagickColors.SteelBlue, (uint)width, (uint)height);
        image.Format = MagickFormat.Jpeg;   // must be set before the profile, or the profile isn't written
        image.Orientation = Orientation.RightTop;    // camera held sideways: viewers rotate 90° clockwise (EXIF 6)
        var exif = new ExifProfile();
        exif.SetValue(ExifTag.Orientation, (ushort)6);
        exif.SetValue(ExifTag.Make, "TestPhone");
        exif.SetValue(ExifTag.Model, "TestPhone 15");
        exif.SetValue(ExifTag.GPSLatitudeRef, "N");
        exif.SetValue(ExifTag.GPSLatitude, Dms(Latitude));
        exif.SetValue(ExifTag.GPSLongitudeRef, "E");
        exif.SetValue(ExifTag.GPSLongitude, Dms(Longitude));
        image.SetProfile(exif);
        return image.ToByteArray();
    }

    public static byte[] Png(int width = 40, int height = 40)
    {
        using var image = new MagickImage(MagickColors.Coral, (uint)width, (uint)height);
        return image.ToByteArray(MagickFormat.Png);
    }

    /// <summary>The first bytes of an MP4 ("ftyp isom") followed by filler: enough for the type check.</summary>
    public static byte[] Mp4(int size = 4096)
    {
        var bytes = new byte[size];
        byte[] header = [0x00, 0x00, 0x00, 0x18, (byte)'f', (byte)'t', (byte)'y', (byte)'p', (byte)'i', (byte)'s', (byte)'o', (byte)'m'];
        header.CopyTo(bytes, 0);
        return bytes;
    }

    /// <summary>A Windows program: what a renamed "photo.jpg" might really be.</summary>
    public static byte[] Exe() => [(byte)'M', (byte)'Z', 0x90, 0x00, 0x03, 0x00, 0x00, 0x00, 0x04, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0x00, 0x00, .. new byte[200]];

    public static Task<HttpResponseMessage> UploadAsync(this HttpClient client, string slug, string kind, byte[] bytes, string fileName, string? contentType = null)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(kind), "kind" },
            { new StringContent("test-token"), "turnstileToken" },
        };
        var file = new ByteArrayContent(bytes);
        if (contentType is not null) file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
        form.Add(file, "file", fileName);
        return client.PostAsync($"/api/ofe/{slug}/files", form);
    }

    /// <summary>Uploads a file and returns its id; fails the test if the upload doesn't succeed.</summary>
    public static async Task<Guid> UploadOkAsync(this HttpClient client, string slug, string kind, byte[]? bytes = null)
    {
        bytes ??= kind == "WalkVideo" ? Mp4() : JpegWithLocation();
        var response = await client.UploadAsync(slug, kind, bytes, kind == "WalkVideo" ? "walk.mp4" : "photo.jpg");
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.ReadJsonAsync()).GetProperty("fileId").GetGuid();
    }

    public sealed record Portfolio(Guid Polaroid, Guid Headshot, Guid FullBody, Guid WalkVideo);

    public static async Task<Portfolio> UploadPortfolioAsync(this HttpClient client, string slug) => new(
        await client.UploadOkAsync(slug, "Polaroid"),
        await client.UploadOkAsync(slug, "Headshot"),
        await client.UploadOkAsync(slug, "FullBody"),
        await client.UploadOkAsync(slug, "WalkVideo"));

    /// <summary>A valid application. Sections are dictionaries so tests can change any answer.</summary>
    public static Dictionary<string, object?> Application(Portfolio files, string? email = null) => new()
    {
        ["turnstileToken"] = "test-token",
        ["keepMeUpdated"] = false,
        ["aboutYou"] = new Dictionary<string, object?>
        {
            ["firstName"] = "Ada", ["lastName"] = "Okafor", ["gender"] = "Female", ["age"] = 22,
            ["email"] = email ?? $"model-{Guid.NewGuid():N}@example.com", ["phoneNumber"] = "0803 123 4567",
        },
        ["measurements"] = new Dictionary<string, object?>
        {
            ["unit"] = "metric", ["height"] = 175, ["weight"] = 58, ["chestBust"] = 84, ["waist"] = 64,
            ["hips"] = 92, ["shoulderWidth"] = 38, ["shoeSize"] = "EU 39", ["topSize"] = "S",
            ["bottomSize"] = "8", ["dressSize"] = "8",
        },
        ["lookAndStyle"] = new Dictionary<string, object?>
        {
            ["skinTone"] = "Dark", ["hairColour"] = "Black", ["hairLength"] = "Medium",
            ["willingToCutOrStyleHair"] = true, ["openToCreativeDirection"] = true,
        },
        ["experience"] = new Dictionary<string, object?>
        {
            ["hasRunwayExperience"] = true, ["yearsOfExperience"] = 2, ["brandsWorkedWith"] = "Lagos Fashion Week",
            ["hasProfessionalTraining"] = false, ["comfortableInHeels"] = "Yes", ["comfortableWithQuickChanges"] = true,
        },
        ["portfolio"] = new Dictionary<string, object?>
        {
            ["polaroidFileId"] = files.Polaroid, ["headshotFileId"] = files.Headshot,
            ["fullBodyFileId"] = files.FullBody, ["walkVideoFileId"] = files.WalkVideo,
            ["instagramOrPortfolioUrl"] = "https://instagram.com/ada.walks",
        },
        ["health"] = new Dictionary<string, object?>
        {
            ["medicalConditions"] = "Asthma (mild)", ["allergies"] = "None", ["canStandForLongPeriods"] = true,
        },
        ["consent"] = new Dictionary<string, object?>
        {
            ["infoAccurate"] = true, ["agreeToRules"] = true, ["consentToDataStorage"] = true,
        },
    };

    public static Dictionary<string, object?> Section(this Dictionary<string, object?> form, string name) =>
        (Dictionary<string, object?>)form[name]!;

    private static Rational[] Dms(double degrees)
    {
        var d = Math.Floor(degrees);
        var minutes = (degrees - d) * 60;
        var m = Math.Floor(minutes);
        var s = (minutes - m) * 60;
        return [new Rational(d), new Rational(m), new Rational(s)];
    }
}

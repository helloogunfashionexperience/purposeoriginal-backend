using System.Net.Http.Headers;
using System.Text.Json;
using ImageMagick;

namespace PurposeOriginal.Api.Tests.Infrastructure;

/// <summary>Helpers for the content (images, gallery, updates) tests.</summary>
public static class ContentTestData
{
    /// <summary>Sends one image as multipart field <c>file</c>, plus any extra text fields.</summary>
    public static Task<HttpResponseMessage> SendImageAsync(
        this HttpClient client, HttpMethod method, string url, byte[]? bytes = null, string fileName = "photo.jpg",
        IReadOnlyDictionary<string, string>? fields = null)
    {
        var form = new MultipartFormDataContent();
        foreach (var (name, value) in fields ?? new Dictionary<string, string>())
            form.Add(new StringContent(value), name);
        var file = new ByteArrayContent(bytes ?? ModelTestData.JpegWithLocation());
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, "file", fileName);
        return client.SendAsync(new HttpRequestMessage(method, url) { Content = form });
    }

    public static byte[] Jpeg(int width, int height)
    {
        using var image = new MagickImage(MagickColors.SeaGreen, (uint)width, (uint)height);
        return image.ToByteArray(MagickFormat.Jpeg);
    }

    /// <summary>The stored file behind an image URL such as https://localhost/media/ofe/…/x.jpg.</summary>
    public static string FileFor(this ApiFactory api, JsonElement image)
    {
        var path = new Uri(image.GetProperty("url").GetString()!).AbsolutePath;
        Assert.StartsWith("/media/", path);
        return Path.Combine(api.PublicMediaPath, path["/media/".Length..].Replace('/', Path.DirectorySeparatorChar));
    }
}

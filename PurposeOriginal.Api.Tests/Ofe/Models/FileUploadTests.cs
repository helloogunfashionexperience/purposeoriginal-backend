using System.Net;
using System.Net.Http.Json;
using ImageMagick;
using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Data;
using PurposeOriginal.Api.Domain.Files;
using PurposeOriginal.Api.Features.Ofe.Models;
using PurposeOriginal.Api.Tests.Infrastructure;

namespace PurposeOriginal.Api.Tests.Ofe.Models;

[Collection(ApiCollection.Name)]
public class FileUploadTests(ApiFactory api) : IAsyncLifetime
{
    private HttpClient _browser = null!;
    private TestEdition _edition = null!;

    public async ValueTask InitializeAsync()
    {
        api.Clock.Reset();
        _browser = api.CreateBrowser();
        _edition = await api.CreateEditionAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<T> Query<T>(Func<AppDbContext, Task<T>> query)
    {
        T result = default!;
        await api.WithDbAsync(async db => result = await query(db));
        return result;
    }

    private async Task<(StoredFile Row, byte[] Bytes)> StoredAsync(Guid fileId)
    {
        var row = await Query(db => db.StoredFiles.AsNoTracking().SingleAsync(f => f.Id == fileId));
        return (row, await File.ReadAllBytesAsync(Path.Combine(api.UploadsPath, row.StorageKey)));
    }

    [Fact]
    public async Task A_photo_is_stored_upright_as_JPEG_without_location_or_camera_data()
    {
        var sample = ModelTestData.JpegWithLocation(64, 32);
        using (var original = new MagickImage(sample))   // the sample really carries a location and a camera name
        {
            Assert.NotNull(original.GetExifProfile()?.GetValue(ExifTag.GPSLatitude));
            Assert.True(Contains(sample, "TestPhone"u8));
        }

        var response = await _browser.UploadAsync(_edition.Slug, "Headshot", sample, "IMG_2041.jpg", "image/jpeg");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var json = await response.ReadJsonAsync();
        Assert.Equal("Headshot", json.GetProperty("kind").GetString());
        Assert.Equal("image/jpeg", json.GetProperty("contentType").GetString());

        var (row, bytes) = await StoredAsync(json.GetProperty("fileId").GetGuid());
        Assert.Equal(FileStatus.Pending, row.Status);
        Assert.Equal(_edition.Id, row.EventId);
        Assert.Equal(bytes.Length, row.SizeBytes);
        Assert.EndsWith(".jpg", row.StorageKey);

        using var image = new MagickImage(bytes);
        Assert.Null(image.GetExifProfile());
        Assert.False(Contains(bytes, "TestPhone"u8));
        // The camera's "rotate 90°" was applied before the tag was removed, so the photo still shows upright.
        Assert.Equal(32u, image.Width);
        Assert.Equal(64u, image.Height);
    }

    [Fact]
    public async Task A_PNG_stays_PNG()
    {
        var response = await _browser.UploadAsync(_edition.Slug, "Polaroid", ModelTestData.Png(), "polaroid.png");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("image/png", (await response.ReadJsonAsync()).GetProperty("contentType").GetString());
    }

    [Fact]
    public async Task A_HEIC_photo_is_converted_to_JPEG()
    {
        byte[] heic;
        try
        {
            using var image = new MagickImage(MagickColors.Olive, 48, 48);
            heic = image.ToByteArray(MagickFormat.Heic);
        }
        catch (MagickException)
        {
            Assert.Skip("This ImageMagick build can't write HEIC, so no sample can be made here.");
            return;
        }

        var response = await _browser.UploadAsync(_edition.Slug, "FullBody", heic, "IMG_0001.HEIC", contentType: null);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var json = await response.ReadJsonAsync();
        Assert.Equal("image/jpeg", json.GetProperty("contentType").GetString());
        var (row, bytes) = await StoredAsync(json.GetProperty("fileId").GetGuid());
        Assert.EndsWith(".jpg", row.StorageKey);
        Assert.Equal(MagickFormat.Jpeg, new MagickImageInfo(bytes).Format);
    }

    [Fact]
    public async Task A_walk_video_is_stored_as_sent()
    {
        var video = ModelTestData.Mp4();
        var response = await _browser.UploadAsync(_edition.Slug, "WalkVideo", video, "walk.mp4", "video/mp4");

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var json = await response.ReadJsonAsync();
        Assert.Equal("video/mp4", json.GetProperty("contentType").GetString());
        var (_, bytes) = await StoredAsync(json.GetProperty("fileId").GetGuid());
        Assert.Equal(video, bytes);
    }

    [Fact]
    public async Task A_renamed_program_is_refused_whatever_its_name_and_type_say()
    {
        var response = await _browser.UploadAsync(_edition.Slug, "Headshot", ModelTestData.Exe(), "photo.jpg", "image/jpeg");

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
        Assert.False(await Query(db => db.StoredFiles.AnyAsync(f => f.EventId == _edition.Id)));
    }

    [Fact]
    public async Task A_video_sent_as_a_photo_and_a_photo_sent_as_the_video_are_refused()
    {
        Assert.Equal(HttpStatusCode.UnsupportedMediaType,
            (await _browser.UploadAsync(_edition.Slug, "Headshot", ModelTestData.Mp4(), "walk.mp4")).StatusCode);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType,
            (await _browser.UploadAsync(_edition.Slug, "WalkVideo", ModelTestData.JpegWithLocation(), "photo.jpg")).StatusCode);
    }

    [Fact]
    public async Task A_corrupt_photo_with_a_JPEG_header_is_refused()
    {
        byte[] broken = [0xFF, 0xD8, 0xFF, 0xE0, .. new byte[500]];

        var response = await _browser.UploadAsync(_edition.Slug, "Headshot", broken, "photo.jpg");

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, response.StatusCode);
    }

    [Fact]
    public async Task A_photo_over_10_MB_is_refused()
    {
        var big = new byte[FileUploadService.MaxPhotoBytes + 1];
        ModelTestData.JpegWithLocation().CopyTo(big, 0);

        var response = await _browser.UploadAsync(_edition.Slug, "Headshot", big, "huge.jpg");

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
    }

    [Fact]
    public async Task Uploads_are_refused_while_the_model_call_is_not_open()
    {
        var notOpen = await api.CreateEditionAsync(castingOpen: false);
        var closed = await api.CreateEditionAsync(castingClosesAt: new DateTime(2027, 1, 10, 0, 0, 0, DateTimeKind.Utc));

        var comingSoon = await _browser.UploadAsync(notOpen.Slug, "Headshot", ModelTestData.JpegWithLocation(), "a.jpg");
        var afterClose = await _browser.UploadAsync(closed.Slug, "Headshot", ModelTestData.JpegWithLocation(), "a.jpg");

        Assert.Equal(HttpStatusCode.Forbidden, comingSoon.StatusCode);
        Assert.Equal("ComingSoon", (await comingSoon.ReadJsonAsync()).GetProperty("state").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, afterClose.StatusCode);
        Assert.Equal("Closed", (await afterClose.ReadJsonAsync()).GetProperty("state").GetString());
    }

    [Fact]
    public async Task Draft_and_unknown_editions_are_not_found()
    {
        var draft = await api.CreateEditionAsync(published: false);

        Assert.Equal(HttpStatusCode.NotFound,
            (await _browser.UploadAsync(draft.Slug, "Headshot", ModelTestData.JpegWithLocation(), "a.jpg")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await _browser.UploadAsync("no-such-edition", "Headshot", ModelTestData.JpegWithLocation(), "a.jpg")).StatusCode);
    }

    [Fact]
    public async Task A_replaced_photo_can_be_deleted_before_submitting()
    {
        var id = await _browser.UploadOkAsync(_edition.Slug, "Headshot");
        var (row, _) = await StoredAsync(id);

        var response = await _browser.DeleteAsync($"/api/ofe/{_edition.Slug}/files/{id}");

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.False(await Query(db => db.StoredFiles.AnyAsync(f => f.Id == id)));
        Assert.False(File.Exists(Path.Combine(api.UploadsPath, row.StorageKey)));
    }

    [Fact]
    public async Task A_file_in_a_submitted_application_cannot_be_deleted()
    {
        var files = await _browser.UploadPortfolioAsync(_edition.Slug);
        var submit = await _browser.PostAsJsonAsync($"/api/ofe/{_edition.Slug}/model-applications", ModelTestData.Application(files));
        Assert.Equal(HttpStatusCode.Created, submit.StatusCode);

        var response = await _browser.DeleteAsync($"/api/ofe/{_edition.Slug}/files/{files.Headshot}");

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.True(await Query(db => db.StoredFiles.AnyAsync(f => f.Id == files.Headshot)));
    }

    [Fact]
    public async Task A_file_cannot_be_deleted_through_another_edition()
    {
        var other = await api.CreateEditionAsync();
        var id = await _browser.UploadOkAsync(_edition.Slug, "Headshot");

        var response = await _browser.DeleteAsync($"/api/ofe/{other.Slug}/files/{id}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static bool Contains(byte[] haystack, ReadOnlySpan<byte> needle) => haystack.AsSpan().IndexOf(needle) >= 0;
}

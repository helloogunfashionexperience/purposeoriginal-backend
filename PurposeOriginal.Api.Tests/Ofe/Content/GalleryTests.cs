using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Tests.Infrastructure;

namespace PurposeOriginal.Api.Tests.Ofe.Content;

[Collection(ApiCollection.Name)]
public class GalleryTests(ApiFactory api) : IAsyncLifetime
{
    private const string Admin = "/api/admin/ofe";
    private HttpClient _admin = null!;
    private TestEdition _edition = null!;

    public async ValueTask InitializeAsync()
    {
        api.Clock.Reset();
        _admin = await api.CreateSignedInBrowserAsync();
        _edition = await api.CreateEditionAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private async Task<Guid> CreateAlbumAsync(string title, string category = "Runway", bool published = true, Guid? editionId = null)
    {
        var response = await _admin.PostAsJsonAsync($"{Admin}/editions/{editionId ?? _edition.Id}/gallery",
            new { title, category, isPublished = published });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return (await response.ReadJsonAsync()).GetProperty("id").GetGuid();
    }

    private async Task<JsonElement> AddPhotoAsync(Guid albumId, string? caption = null)
    {
        var fields = caption is null ? null : new Dictionary<string, string> { ["caption"] = caption, ["altText"] = $"Alt {caption}" };
        var response = await _admin.SendImageAsync(HttpMethod.Post, $"{Admin}/gallery/albums/{albumId}/photos", fields: fields);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.ReadJsonAsync();
    }

    private Task<JsonElement> PublicGalleryAsync() =>
        api.CreateBrowser().GetFromJsonAsync<JsonElement>($"/api/ofe/{_edition.Slug}/gallery");

    [Fact]
    public async Task Public_gallery_shows_published_albums_with_photos_and_the_first_photo_as_cover()
    {
        var runway = await CreateAlbumAsync("Runway night", "Runway");
        var hidden = await CreateAlbumAsync("Still uploading", "BehindTheScenes", published: false);
        await CreateAlbumAsync("Nothing yet", "Audience");
        var first = await AddPhotoAsync(runway, "Opening look");
        var second = await AddPhotoAsync(runway, "Finale");
        await AddPhotoAsync(hidden);
        Assert.Equal(0, first.GetProperty("sortOrder").GetInt32());
        Assert.Equal(1, second.GetProperty("sortOrder").GetInt32());

        var gallery = await PublicGalleryAsync();
        var album = Assert.Single(gallery.GetProperty("albums").EnumerateArray());
        Assert.Equal("Runway night", album.GetProperty("title").GetString());
        Assert.Equal("Runway", album.GetProperty("category").GetString());
        Assert.Equal(2, album.GetProperty("photoCount").GetInt32());
        Assert.Equal(first.GetProperty("image").GetProperty("url").GetString(), album.GetProperty("cover").GetProperty("url").GetString());

        // Moving the second photo to the front makes it the cover.
        var moved = await _admin.PutAsJsonAsync($"{Admin}/gallery/photos/{second.GetProperty("id").GetGuid()}",
            new { caption = "Finale", altText = "Alt Finale", sortOrder = 0 });
        Assert.Equal(HttpStatusCode.OK, moved.StatusCode);
        await _admin.PutAsJsonAsync($"{Admin}/gallery/photos/{first.GetProperty("id").GetGuid()}", new { caption = "Opening look", sortOrder = 5 });

        var detail = await api.CreateBrowser().GetFromJsonAsync<JsonElement>($"/api/ofe/gallery/{runway}");
        Assert.Equal(["Finale", "Opening look"], detail.GetProperty("photos").EnumerateArray().Select(p => p.GetProperty("caption").GetString()));
        Assert.Equal("Alt Finale", detail.GetProperty("photos")[0].GetProperty("altText").GetString());
        Assert.Equal(_edition.Slug, detail.GetProperty("editionSlug").GetString());

        Assert.Equal(HttpStatusCode.NotFound, (await api.CreateBrowser().GetAsync($"/api/ofe/gallery/{hidden}")).StatusCode);
    }

    [Fact]
    public async Task Gallery_of_a_draft_edition_is_not_public()
    {
        var draft = await api.CreateEditionAsync(published: false);
        var album = await CreateAlbumAsync("Preview", editionId: draft.Id);
        await AddPhotoAsync(album);

        var anonymous = api.CreateBrowser();
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync($"/api/ofe/{draft.Slug}/gallery")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await anonymous.GetAsync($"/api/ofe/gallery/{album}")).StatusCode);
    }

    [Fact]
    public async Task Publishing_an_album_is_an_update_and_is_logged()
    {
        var album = await CreateAlbumAsync("Models backstage", "Models", published: false);
        await AddPhotoAsync(album);
        Assert.Empty((await PublicGalleryAsync()).GetProperty("albums").EnumerateArray());

        var response = await _admin.PutAsJsonAsync($"{Admin}/gallery/albums/{album}", new { title = "Models backstage", category = "Models", isPublished = true });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Single((await PublicGalleryAsync()).GetProperty("albums").EnumerateArray());
        Assert.Contains(api.AdminActions.Lines, l => l.Contains("GalleryAlbumPublished") && l.Contains(album.ToString()));
    }

    [Fact]
    public async Task Deleting_an_album_deletes_its_photos_and_their_files()
    {
        var album = await CreateAlbumAsync("To delete");
        var files = new[] { await AddPhotoAsync(album), await AddPhotoAsync(album) }
            .Select(p => api.FileFor(p.GetProperty("image"))).ToList();
        Assert.All(files, f => Assert.True(File.Exists(f)));

        Assert.Equal(HttpStatusCode.NoContent, (await _admin.DeleteAsync($"{Admin}/gallery/albums/{album}")).StatusCode);
        Assert.All(files, f => Assert.False(File.Exists(f)));
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.GetAsync($"{Admin}/gallery/albums/{album}")).StatusCode);
        var remaining = await api.QueryAsync(db => db.GalleryPhotos.CountAsync(p => p.AlbumId == album));
        Assert.Equal(0, remaining);
    }

    [Fact]
    public async Task Deleting_a_photo_removes_its_file()
    {
        var album = await CreateAlbumAsync("One photo");
        var photo = await AddPhotoAsync(album);
        var file = api.FileFor(photo.GetProperty("image"));

        Assert.Equal(HttpStatusCode.NoContent, (await _admin.DeleteAsync($"{Admin}/gallery/photos/{photo.GetProperty("id").GetGuid()}")).StatusCode);
        Assert.False(File.Exists(file));
    }

    [Fact]
    public async Task Album_needs_a_known_category_and_photos_must_be_images()
    {
        var bad = await _admin.PostAsJsonAsync($"{Admin}/editions/{_edition.Id}/gallery", new { title = "X", category = 99 });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.NotEmpty(await bad.FieldErrorsAsync("category"));

        var album = await CreateAlbumAsync("Checks");
        var exe = await _admin.SendImageAsync(HttpMethod.Post, $"{Admin}/gallery/albums/{album}/photos", ModelTestData.Exe(), "photo.jpg");
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, exe.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound,
            (await _admin.SendImageAsync(HttpMethod.Post, $"{Admin}/gallery/albums/{Guid.NewGuid()}/photos")).StatusCode);
    }

    [Fact]
    public async Task Admin_lists_every_album_with_counts()
    {
        var hidden = await CreateAlbumAsync("Hidden", published: false);
        await AddPhotoAsync(hidden);
        var list = await _admin.GetFromJsonAsync<JsonElement>($"{Admin}/editions/{_edition.Id}/gallery");
        var entry = list.EnumerateArray().Single(a => a.GetProperty("id").GetGuid() == hidden);
        Assert.False(entry.GetProperty("isPublished").GetBoolean());
        Assert.Equal(1, entry.GetProperty("photoCount").GetInt32());

        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateBrowser().GetAsync($"{Admin}/editions/{_edition.Id}/gallery")).StatusCode);
    }
}

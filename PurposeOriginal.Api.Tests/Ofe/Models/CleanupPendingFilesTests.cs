using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PurposeOriginal.Api.Features.Ofe.Models;
using PurposeOriginal.Api.Tests.Infrastructure;

namespace PurposeOriginal.Api.Tests.Ofe.Models;

[Collection(ApiCollection.Name)]
public class CleanupPendingFilesTests(ApiFactory api) : IAsyncLifetime
{
    public ValueTask InitializeAsync()
    {
        api.Clock.Reset();
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync()
    {
        api.Clock.Reset();
        return ValueTask.CompletedTask;
    }

    private async Task<int> RunCleanupAsync()
    {
        await using var scope = api.Services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<FileUploadService>().DeleteStalePendingAsync();
    }

    private async Task<string?> KeyOf(Guid id)
    {
        string? key = null;
        await api.WithDbAsync(async db => key = await db.StoredFiles.Where(f => f.Id == id).Select(f => f.StorageKey).FirstOrDefaultAsync());
        return key;
    }

    [Fact]
    public async Task Unused_uploads_older_than_24_hours_are_deleted_and_attached_ones_never_are()
    {
        var edition = await api.CreateEditionAsync();
        var browser = api.CreateBrowser();

        var abandoned = await browser.UploadOkAsync(edition.Slug, "Headshot");
        var abandonedKey = (await KeyOf(abandoned))!;
        var submitted = await browser.UploadPortfolioAsync(edition.Slug);
        Assert.Equal(HttpStatusCode.Created,
            (await browser.PostAsJsonAsync($"/api/ofe/{edition.Slug}/model-applications", ModelTestData.Application(submitted))).StatusCode);

        api.Clock.Set(TestClock.Default.AddHours(23));
        var recent = await browser.UploadOkAsync(edition.Slug, "Polaroid");

        api.Clock.Set(TestClock.Default.AddHours(24).AddMinutes(1));
        await RunCleanupAsync();

        Assert.Null(await KeyOf(abandoned));
        Assert.False(File.Exists(Path.Combine(api.UploadsPath, abandonedKey)));
        Assert.NotNull(await KeyOf(recent));
        foreach (var id in new[] { submitted.Polaroid, submitted.Headshot, submitted.FullBody, submitted.WalkVideo })
        {
            var key = await KeyOf(id);
            Assert.NotNull(key);
            Assert.True(File.Exists(Path.Combine(api.UploadsPath, key)));
        }
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Domain.Ofe.Events;
using PurposeOriginal.Api.Tests.Infrastructure;

namespace PurposeOriginal.Api.Tests.Ofe.Events;

[Collection(ApiCollection.Name)]
public class EditionsTests(ApiFactory api) : IAsyncLifetime
{
    private const string Admin = "/api/admin/ofe/editions";
    private HttpClient _admin = null!;

    public async ValueTask InitializeAsync()
    {
        api.Clock.Reset();
        _admin = await api.CreateSignedInBrowserAsync();
    }

    public ValueTask DisposeAsync()
    {
        api.Clock.Reset();
        return ValueTask.CompletedTask;
    }

    private static string NewSlug() => $"ofe-test-{Guid.NewGuid():N}"[..20];

    private async Task<JsonElement> CreateAsync(string slug, DateTimeOffset? startsAt = null, DateTimeOffset? endsAt = null)
    {
        var start = startsAt ?? new DateTimeOffset(2027, 12, 1, 10, 0, 0, TimeSpan.FromHours(1));
        var response = await _admin.PostAsJsonAsync(Admin, new
        {
            slug,
            name = "Ogun Fashion Experience Test",
            startsAt = start,
            endsAt = endsAt ?? start.AddHours(12),
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        return await response.ReadJsonAsync();
    }

    private static Guid IdOf(JsonElement edition) => edition.GetProperty("id").GetGuid();

    [Fact]
    public async Task Create_then_get_returns_the_edition_as_a_draft()
    {
        var slug = NewSlug();
        var created = await CreateAsync(slug);

        var get = await (await _admin.GetAsync($"{Admin}/{IdOf(created)}")).ReadJsonAsync();
        Assert.Equal(slug, get.GetProperty("slug").GetString());
        Assert.Equal("Draft", get.GetProperty("status").GetString());
        Assert.False(get.GetProperty("slugLocked").GetBoolean());
        Assert.Equal("ComingSoon", get.GetProperty("volunteering").GetProperty("state").GetString());
        Assert.Equal(JsonValueKind.Null, get.GetProperty("venue").ValueKind);   // "to be announced"
    }

    [Fact]
    public async Task Dates_are_stored_in_utc()
    {
        var created = await CreateAsync(NewSlug(), new DateTimeOffset(2027, 12, 1, 10, 0, 0, TimeSpan.FromHours(1)));
        Assert.Equal(new DateTime(2027, 12, 1, 9, 0, 0, DateTimeKind.Utc), created.GetProperty("startsAt").GetDateTime().ToUniversalTime());
    }

    [Fact]
    public async Task A_duplicate_slug_is_a_conflict()
    {
        var slug = NewSlug();
        await CreateAsync(slug);

        var again = await _admin.PostAsJsonAsync(Admin, new
        {
            slug, name = "Duplicate", startsAt = DateTimeOffset.Parse("2027-12-01T10:00:00Z"), endsAt = DateTimeOffset.Parse("2027-12-01T20:00:00Z"),
        });
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
    }

    [Theory]
    [InlineData("current")]     // clashes with GET /api/ofe/current
    [InlineData("OFE 2027")]    // not a valid link
    public async Task Invalid_or_reserved_slugs_are_rejected(string slug)
    {
        var response = await _admin.PostAsJsonAsync(Admin, new
        {
            slug, name = "Bad slug", startsAt = DateTimeOffset.Parse("2027-12-01T10:00:00Z"), endsAt = DateTimeOffset.Parse("2027-12-01T20:00:00Z"),
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotEmpty(await response.FieldErrorsAsync("slug"));
    }

    [Fact]
    public async Task The_event_must_end_after_it_starts()
    {
        var response = await _admin.PostAsJsonAsync(Admin, new
        {
            slug = NewSlug(), name = "Backwards", startsAt = DateTimeOffset.Parse("2027-12-01T10:00:00Z"), endsAt = DateTimeOffset.Parse("2027-12-01T09:00:00Z"),
        });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotEmpty(await response.FieldErrorsAsync("endsAt"));
    }

    [Fact]
    public async Task Form_dates_need_an_open_date_before_a_close_date_and_close_after_open()
    {
        var id = IdOf(await CreateAsync(NewSlug()));

        var closeWithoutOpen = await _admin.PutAsJsonAsync($"{Admin}/{id}/form-dates",
            new { volunteeringClosesAt = DateTimeOffset.Parse("2027-03-01T00:00:00Z") });
        Assert.Equal(HttpStatusCode.BadRequest, closeWithoutOpen.StatusCode);
        Assert.NotEmpty(await closeWithoutOpen.FieldErrorsAsync("volunteeringClosesAt"));

        var closeBeforeOpen = await _admin.PutAsJsonAsync($"{Admin}/{id}/form-dates", new
        {
            castingOpensAt = DateTimeOffset.Parse("2027-03-01T00:00:00Z"),
            castingClosesAt = DateTimeOffset.Parse("2027-02-01T00:00:00Z"),
        });
        Assert.Equal(HttpStatusCode.BadRequest, closeBeforeOpen.StatusCode);
        Assert.NotEmpty(await closeBeforeOpen.FieldErrorsAsync("castingClosesAt"));
    }

    [Fact]
    public async Task Form_dates_can_be_set_independently_and_drive_the_form_state()
    {
        var id = IdOf(await CreateAsync(NewSlug()));

        // Volunteering open with no close date; casting opens later; registration not decided.
        var response = await _admin.PutAsJsonAsync($"{Admin}/{id}/form-dates", new
        {
            volunteeringOpensAt = TestClock.Default.AddDays(-1),
            castingOpensAt = TestClock.Default.AddDays(30),
            castingClosesAt = TestClock.Default.AddDays(60),
        });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var edition = await response.ReadJsonAsync();
        Assert.Equal("Open", edition.GetProperty("volunteering").GetProperty("state").GetString());
        Assert.Equal(JsonValueKind.Null, edition.GetProperty("volunteering").GetProperty("closesAt").ValueKind);
        Assert.Equal("OpensSoon", edition.GetProperty("casting").GetProperty("state").GetString());
        Assert.Equal("ComingSoon", edition.GetProperty("registration").GetProperty("state").GetString());
    }

    [Fact]
    public async Task A_draft_is_invisible_to_the_public_until_published()
    {
        var slug = NewSlug();
        var id = IdOf(await CreateAsync(slug));
        var visitor = api.CreateBrowser();

        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync($"/api/ofe/{slug}")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await _admin.PostAsync($"{Admin}/{id}/publish", null)).StatusCode);
        var published = await visitor.GetAsync($"/api/ofe/{slug}");
        Assert.Equal(HttpStatusCode.OK, published.StatusCode);
        Assert.Equal("ComingSoon", (await published.ReadJsonAsync()).GetProperty("registration").GetProperty("state").GetString());

        Assert.Equal(HttpStatusCode.OK, (await _admin.PostAsync($"{Admin}/{id}/unpublish", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await visitor.GetAsync($"/api/ofe/{slug}")).StatusCode);
    }

    [Fact]
    public async Task The_slug_can_change_before_publishing_but_not_after()
    {
        var id = IdOf(await CreateAsync(NewSlug()));
        object Update(string slug) => new
        {
            slug, name = "Renamed", startsAt = DateTimeOffset.Parse("2027-12-01T10:00:00Z"), endsAt = DateTimeOffset.Parse("2027-12-01T20:00:00Z"),
        };

        Assert.Equal(HttpStatusCode.OK, (await _admin.PutAsJsonAsync($"{Admin}/{id}", Update(NewSlug()))).StatusCode);

        await _admin.PostAsync($"{Admin}/{id}/publish", null);
        await _admin.PostAsync($"{Admin}/{id}/unpublish", null);   // still locked: links may already be out

        var afterPublish = await _admin.PutAsJsonAsync($"{Admin}/{id}", Update(NewSlug()));
        Assert.Equal(HttpStatusCode.BadRequest, afterPublish.StatusCode);
        Assert.NotEmpty(await afterPublish.FieldErrorsAsync("slug"));
    }

    [Fact]
    public async Task Current_is_the_next_unfinished_published_edition_else_the_latest_past_one()
    {
        // Far-future dates so editions from other tests don't interfere.
        var earlier = IdOf(await CreateAsync(NewSlug(), DateTimeOffset.Parse("2091-06-01T10:00:00Z")));
        var later = IdOf(await CreateAsync(NewSlug(), DateTimeOffset.Parse("2092-06-01T10:00:00Z")));
        var draft = await CreateAsync(NewSlug(), DateTimeOffset.Parse("2091-01-01T10:00:00Z"));   // never published
        await _admin.PostAsync($"{Admin}/{earlier}/publish", null);
        await _admin.PostAsync($"{Admin}/{later}/publish", null);

        var earlierSlug = (await (await _admin.GetAsync($"{Admin}/{earlier}")).ReadJsonAsync()).GetProperty("slug").GetString();
        var laterSlug = (await (await _admin.GetAsync($"{Admin}/{later}")).ReadJsonAsync()).GetProperty("slug").GetString();
        var visitor = api.CreateBrowser();

        api.Clock.Set(DateTimeOffset.Parse("2090-01-01T00:00:00Z"));
        Assert.Equal(earlierSlug, (await (await visitor.GetAsync("/api/ofe/current")).ReadJsonAsync()).GetProperty("slug").GetString());

        api.Clock.Set(DateTimeOffset.Parse("2091-07-01T00:00:00Z"));
        Assert.Equal(laterSlug, (await (await visitor.GetAsync("/api/ofe/current")).ReadJsonAsync()).GetProperty("slug").GetString());

        api.Clock.Set(DateTimeOffset.Parse("2099-01-01T00:00:00Z"));
        Assert.Equal(laterSlug, (await (await visitor.GetAsync("/api/ofe/current")).ReadJsonAsync()).GetProperty("slug").GetString());
        Assert.NotEqual(draft.GetProperty("slug").GetString(), laterSlug);
    }

    [Fact]
    public async Task The_database_rejects_a_close_date_without_an_open_date()
    {
        await api.WithDbAsync(async db =>
        {
            db.Events.Add(new Event
            {
                Slug = NewSlug(), Name = "Bad dates",
                StartsAt = new DateTime(2027, 12, 1, 9, 0, 0, DateTimeKind.Utc),
                EndsAt = new DateTime(2027, 12, 1, 21, 0, 0, DateTimeKind.Utc),
                RegistrationClosesAt = new DateTime(2027, 11, 1, 0, 0, 0, DateTimeKind.Utc),
            });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        });
    }

    [Fact]
    public async Task Unknown_edition_returns_404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.GetAsync($"{Admin}/{Guid.NewGuid()}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await api.CreateBrowser().GetAsync("/api/ofe/no-such-edition")).StatusCode);
    }
}

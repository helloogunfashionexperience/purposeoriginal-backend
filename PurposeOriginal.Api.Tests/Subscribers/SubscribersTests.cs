using System.Net;
using System.Net.Http.Json;
using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Domain.Mailing;
using PurposeOriginal.Api.Tests.Infrastructure;

namespace PurposeOriginal.Api.Tests.Subscribers;

[Collection(ApiCollection.Name)]
public class SubscribersTests(ApiFactory api)
{
    private readonly HttpClient _public = api.CreateBrowser();

    private async Task<Subscriber> GetAsync(string email)
    {
        Subscriber s = null!;
        await api.WithDbAsync(async db => s = await db.Subscribers.AsNoTracking().SingleAsync(x => x.Email == email));
        return s;
    }

    private static string NewEmail() => $"sub-{Guid.NewGuid():N}@example.com";

    [Fact]
    public async Task Get_ofe_updates_subscribes_once_however_often_it_is_sent()
    {
        var email = NewEmail();

        Assert.Equal(HttpStatusCode.NoContent, (await _public.PostAsJsonAsync("/api/subscribers", new { email })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _public.PostAsJsonAsync("/api/subscribers", new { email = email.ToUpperInvariant() })).StatusCode);

        var s = await GetAsync(email);
        Assert.Equal(SubscriberSource.Direct, s.Source);
        Assert.Null(s.SourceEventId);
    }

    [Fact]
    public async Task An_invalid_email_is_rejected()
    {
        var response = await _public.PostAsJsonAsync("/api/subscribers", new { email = "nope" });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task Unsubscribe_stops_everything_and_an_unknown_token_is_404()
    {
        var email = NewEmail();
        await _public.PostAsJsonAsync("/api/subscribers", new { email });
        var token = (await GetAsync(email)).UnsubscribeToken;

        Assert.Equal(HttpStatusCode.NoContent, (await _public.PostAsync($"/api/subscribers/unsubscribe/{token}", null)).StatusCode);
        Assert.NotNull((await GetAsync(email)).UnsubscribedAt);
        Assert.Equal(HttpStatusCode.NotFound, (await _public.PostAsync("/api/subscribers/unsubscribe/not-a-real-token", null)).StatusCode);
    }

    [Fact]
    public async Task Two_forms_make_one_subscriber_and_only_a_fresh_tick_resubscribes()
    {
        var email = NewEmail();
        var first = await api.CreateEditionAsync();
        var second = await api.CreateEditionAsync();

        // Ticked on the volunteer form, then "Get OFE updates": still one row, first source kept.
        var form = OfeTestData.VolunteerForm(first.Team("Media"), email);
        form["keepMeUpdated"] = true;
        await _public.PostAsJsonAsync($"/api/ofe/{first.Slug}/volunteers", form);
        await _public.PostAsJsonAsync("/api/subscribers", new { email });
        var s = await GetAsync(email);
        Assert.Equal(SubscriberSource.Volunteer, s.Source);

        await _public.PostAsync($"/api/subscribers/unsubscribe/{s.UnsubscribeToken}", null);

        // Unsubscribed + unticked box on another form: stays unsubscribed.
        var unticked = OfeTestData.VolunteerForm(second.Team("Media"), email);
        await _public.PostAsJsonAsync($"/api/ofe/{second.Slug}/volunteers", unticked);
        Assert.NotNull((await GetAsync(email)).UnsubscribedAt);

        // A fresh tick re-subscribes (here via the "already registered" path).
        unticked["keepMeUpdated"] = true;
        var again = await _public.PostAsJsonAsync($"/api/ofe/{second.Slug}/volunteers", unticked);
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.Null((await GetAsync(email)).UnsubscribedAt);
    }
}

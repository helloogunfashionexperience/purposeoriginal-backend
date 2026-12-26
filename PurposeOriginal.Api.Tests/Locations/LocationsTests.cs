using System.Net;
using PurposeOriginal.Api.Tests.Infrastructure;

namespace PurposeOriginal.Api.Tests.Locations;

[Collection(ApiCollection.Name)]
public class LocationsTests(ApiFactory api)
{
    [Fact]
    public async Task Nigeria_has_36_states_and_the_fct()
    {
        var states = (await (await api.CreateBrowser().GetAsync("/api/locations/states?country=NG")).ReadJsonAsync())
            .EnumerateArray().Select(s => s.GetString()).ToList();

        Assert.Equal(37, states.Count);
        Assert.Contains("Ogun", states);
        Assert.Contains("Federal Capital Territory", states);
    }

    [Fact]
    public async Task An_unlisted_country_is_404()
    {
        var response = await api.CreateBrowser().GetAsync("/api/locations/states?country=GH");
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}

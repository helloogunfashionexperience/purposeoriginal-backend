using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Data.Seed;
using PurposeOriginal.Api.Domain.Ofe.Events;
using PurposeOriginal.Api.Tests.Infrastructure;

namespace PurposeOriginal.Api.Tests.Seed;

[Collection(ApiCollection.Name)]
public class OfeSeedTests(ApiFactory api)
{
    /// <summary>A dev database from milestone 1 has ofe-2027 without teams: the seed adds them to the existing edition.</summary>
    [Fact]
    public async Task The_sample_seed_adds_teams_to_an_existing_sample_edition()
    {
        await api.WithDbAsync(async db =>
        {
            db.Events.Add(new Event
            {
                Slug = "ofe-2027", Name = "Ogun Fashion Experience 2027",
                StartsAt = new DateTime(2027, 12, 1, 9, 0, 0, DateTimeKind.Utc),
                EndsAt = new DateTime(2027, 12, 1, 21, 0, 0, DateTimeKind.Utc),
            });
            await db.SaveChangesAsync();
        });

        await api.WithDbAsync(db => OfeSeed.RunAsync(db));
        await api.WithDbAsync(db => OfeSeed.RunAsync(db));   // running again changes nothing

        await api.WithDbAsync(async db =>
        {
            var teams = await db.VolunteerDepartments.Where(d => d.Event.Slug == "ofe-2027").ToListAsync();
            Assert.Equal(5, teams.Count);
            Assert.All(teams, t => Assert.True(t.IsActive && t.WhatsappUrl is not null));
        });
    }
}

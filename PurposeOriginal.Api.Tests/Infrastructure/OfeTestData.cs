using PurposeOriginal.Api.Domain.Ofe.Events;
using PurposeOriginal.Api.Domain.Ofe.Models;
using PurposeOriginal.Api.Domain.Ofe.Tickets;
using PurposeOriginal.Api.Domain.Ofe.Volunteers;
using PurposeOriginal.Api.Features.Ofe.Volunteers;

namespace PurposeOriginal.Api.Tests.Infrastructure;

/// <summary>An edition written straight to the database, with its five default teams switched on.</summary>
public sealed record TestEdition(
    Guid Id, string Slug, IReadOnlyDictionary<string, Guid> Teams, Guid CastingId, Guid RegularTypeId, Guid VipTypeId)
{
    public Guid Team(string name) => Teams[name];
}

public static class OfeTestData
{
    public const long VipPriceKobo = 2_000_000;

    public static string NewSlug(string prefix = "ofe") => $"{prefix}-{Guid.NewGuid():N}"[..24];

    /// <summary>
    /// Published, 1 Dec 2027, volunteering and the model call open from 1 Jan 2027 (the test clock is 15 Jan 2027)
    /// unless told otherwise. The casting takes ages 16 and over and has a selected-models WhatsApp link.
    /// Registration is open too, with Regular (free, max 1) and VIP (N20,000, max 5) on sale.
    /// </summary>
    public static async Task<TestEdition> CreateEditionAsync(
        this ApiFactory api,
        bool published = true,
        DateTime? volunteeringOpensAt = null,
        DateTime? volunteeringClosesAt = null,
        bool noVolunteeringDates = false,
        DateTime? castingClosesAt = null,
        bool castingOpen = true,
        int? minAge = 16,
        int? maxAge = null,
        string? selectedWhatsappUrl = "https://chat.whatsapp.com/selected-models-test",
        bool registrationOpen = true,
        int regularQuantity = 100,
        int vipQuantity = 50)
    {
        var e = new Event
        {
            Slug = NewSlug(),
            Name = "OFE test edition",
            Status = published ? EventStatus.Published : EventStatus.Draft,
            PublishedAt = published ? TestClock.Default.UtcDateTime : null,
            StartsAt = new DateTime(2027, 12, 1, 9, 0, 0, DateTimeKind.Utc),
            EndsAt = new DateTime(2027, 12, 1, 21, 0, 0, DateTimeKind.Utc),
            VolunteeringOpensAt = noVolunteeringDates ? null : volunteeringOpensAt ?? new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc),
            VolunteeringClosesAt = noVolunteeringDates ? null : volunteeringClosesAt,
            CastingOpensAt = castingOpen ? new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc) : null,
            CastingClosesAt = castingClosesAt,
            RegistrationOpensAt = registrationOpen ? new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc) : null,
        };
        var regular = new TicketType { Name = "Regular", PriceKobo = 0, Quantity = regularQuantity, MaxPerOrder = 1 };
        var vip = new TicketType { Name = "VIP", PriceKobo = VipPriceKobo, Quantity = vipQuantity, MaxPerOrder = 5 };
        e.TicketTypes.Add(regular);
        e.TicketTypes.Add(vip);
        var casting = new Casting
        {
            Title = "Test casting", MinAge = minAge, MaxAge = maxAge, SelectedWhatsappUrl = selectedWhatsappUrl,
        };
        e.Castings.Add(casting);
        foreach (var team in DefaultDepartments.Create())
        {
            team.IsActive = true;
            team.WhatsappUrl = $"https://chat.whatsapp.com/{team.Name.Replace(" ", "")}{Guid.NewGuid():N}"[..60];
            e.Departments.Add(team);
        }

        await api.WithDbAsync(async db => { db.Events.Add(e); await db.SaveChangesAsync(); });
        return new TestEdition(e.Id, e.Slug, e.Departments.ToDictionary(d => d.Name, d => d.Id), casting.Id, regular.Id, vip.Id);
    }

    public static Task AddTeamAsync(this ApiFactory api, Guid editionId, string name, bool isActive, string? link = null) =>
        api.WithDbAsync(async db =>
        {
            db.VolunteerDepartments.Add(new VolunteerDepartment { EventId = editionId, Name = name, IsActive = isActive, WhatsappUrl = link });
            await db.SaveChangesAsync();
        });

    /// <summary>A valid volunteer form body; override fields with <c>with</c>-style anonymous objects in tests.</summary>
    public static Dictionary<string, object?> VolunteerForm(Guid departmentId, string? email = null) => new()
    {
        ["firstName"] = "Ada",
        ["lastName"] = "Okafor",
        ["gender"] = "Female",
        ["email"] = email ?? $"vol-{Guid.NewGuid():N}@example.com",
        ["phoneNumber"] = "0803 123 4567",
        ["state"] = "Ogun",
        ["city"] = "Abeokuta",
        ["departmentId"] = departmentId,
        ["keepMeUpdated"] = false,
    };
}

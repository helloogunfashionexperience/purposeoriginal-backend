using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Domain.Ofe.Events;
using PurposeOriginal.Api.Domain.Ofe.Models;
using PurposeOriginal.Api.Domain.Ofe.Tickets;
using PurposeOriginal.Api.Features.Ofe.Volunteers;

namespace PurposeOriginal.Api.Data.Seed;

/// <summary>
/// Sample data for local development: a Draft OFE 2027 edition with placeholder dates and its five volunteer teams,
/// switched on with placeholder WhatsApp links so the volunteer form works locally.
/// Off in production, where staff create the real edition (which gets its teams switched off, without links).
/// Ticket types: Regular (free) and VIP (₦20,000 working price), with placeholder quantities.
/// </summary>
public static class OfeSeed
{
    private const string Slug = "ofe-2027";

    public static async Task RunAsync(AppDbContext db, CancellationToken ct = default)
    {
        var edition = await db.Events.Include(e => e.Departments).Include(e => e.Castings).AsSingleQuery()
            .FirstOrDefaultAsync(e => e.Slug == Slug, ct);
        if (edition is null)
        {
            if (await db.Events.AnyAsync(ct))
                return;   // someone already set up their own editions locally

            edition = new Event
            {
                Slug = Slug,
                Name = "Ogun Fashion Experience 2027",
                Status = EventStatus.Draft,
                // Placeholder dates for development only: 1 Dec 2027, 10:00–22:00 Lagos time (UTC+1).
                StartsAt = new DateTime(2027, 12, 1, 9, 0, 0, DateTimeKind.Utc),
                EndsAt = new DateTime(2027, 12, 1, 21, 0, 0, DateTimeKind.Utc),
                Venue = null,
            };
            db.Events.Add(edition);
        }

        if (edition.Departments.Count == 0)
        {
            foreach (var team in DefaultDepartments.Create())
            {
                team.Event = edition;
                team.IsActive = true;
                team.WhatsappUrl = $"https://chat.whatsapp.com/dev-{Slugify(team.Name)}";
                db.VolunteerDepartments.Add(team);   // explicit Add: see BaseEntity
            }
        }

        if (edition.Castings.Count == 0)
        {
            db.Castings.Add(new Casting
            {
                Event = edition,
                Title = "OFE 2027 runway casting",
                MinAge = 16,                                              // placeholder until the client decides
                SelectedWhatsappUrl = "https://chat.whatsapp.com/dev-selected-models",
            });
        }

        if (!await db.TicketTypes.AnyAsync(t => t.EventId == edition.Id, ct))
        {
            db.TicketTypes.Add(new TicketType
            {
                Event = edition, Name = "Regular", Description = "Free entry. One per person.",
                PriceKobo = 0, Quantity = 500, MaxPerOrder = 1,                 // placeholder capacity
            });
            db.TicketTypes.Add(new TicketType
            {
                Event = edition, Name = "VIP", Description = "Front-row seating.",
                PriceKobo = 2_000_000, Quantity = 100, MaxPerOrder = 5,        // ₦20,000: working price, client to confirm
            });
        }

        await db.SaveChangesAsync(ct);
    }

    private static string Slugify(string name) => name.ToLowerInvariant().Replace(' ', '-');
}

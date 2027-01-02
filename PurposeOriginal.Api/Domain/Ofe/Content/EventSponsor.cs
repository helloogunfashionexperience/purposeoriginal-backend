using PurposeOriginal.Api.Domain.Common;
using PurposeOriginal.Api.Domain.Ofe.Events;

namespace PurposeOriginal.Api.Domain.Ofe.Content;

/// <summary>
/// A sponsor or partner of one edition (OFE-06). One row per edition: a returning sponsor is added again, since the
/// tier and logo often change. Tiers are free text ("Headline", "Gold", "Media partner"), shown in SortOrder.
/// </summary>
public class EventSponsor : BaseEntity
{
    public Guid EventId { get; set; }
    public Event Event { get; set; } = null!;
    public string Name { get; set; } = "";
    public string Tier { get; set; } = "";
    public string? WebsiteUrl { get; set; }
    public StoredImage? Logo { get; set; }
    public int SortOrder { get; set; }
}

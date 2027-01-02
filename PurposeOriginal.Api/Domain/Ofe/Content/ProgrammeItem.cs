using PurposeOriginal.Api.Domain.Common;
using PurposeOriginal.Api.Domain.Ofe.Events;

namespace PurposeOriginal.Api.Domain.Ofe.Content;

/// <summary>One slot in an edition's programme (OFE-03), e.g. "2:00 pm Runway: emerging designers".</summary>
public class ProgrammeItem : BaseEntity
{
    public Guid EventId { get; set; }
    public Event Event { get; set; } = null!;
    public DateTime StartsAt { get; set; }          // UTC, shown in Lagos time
    public DateTime? EndsAt { get; set; }
    public string Title { get; set; } = "";
    public string? Description { get; set; }
    public string? Location { get; set; }           // e.g. "Main hall"
}

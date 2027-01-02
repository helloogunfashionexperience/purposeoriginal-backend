using PurposeOriginal.Api.Domain.Common;
using PurposeOriginal.Api.Domain.Ofe.Events;

namespace PurposeOriginal.Api.Domain.Ofe.Content;

public enum EventPersonRole { Speaker, Designer, Performer, Mentor }

/// <summary>Someone featured on an edition's page (OFE-03). A P2 talent profile can be linked later.</summary>
public class EventPerson : BaseEntity
{
    public Guid EventId { get; set; }
    public Event Event { get; set; } = null!;
    public string Name { get; set; } = "";
    public EventPersonRole Role { get; set; }
    public string? Title { get; set; }              // e.g. "Creative director, Lagos Fashion House"
    public string? Bio { get; set; }
    public string? LinkUrl { get; set; }            // Instagram or website
    public StoredImage? Photo { get; set; }
    public int SortOrder { get; set; }              // lowest first within the edition
}

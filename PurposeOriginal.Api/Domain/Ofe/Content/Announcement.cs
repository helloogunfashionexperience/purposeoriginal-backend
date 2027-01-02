using PurposeOriginal.Api.Domain.Common;
using PurposeOriginal.Api.Domain.Ofe.Events;

namespace PurposeOriginal.Api.Domain.Ofe.Content;

/// <summary>An OFE update (OFE-05). Screens say "Updates". A draft until PublishedAt, which can be in the future.</summary>
public class Announcement : BaseEntity
{
    public Guid? EventId { get; set; }              // null = about OFE in general
    public Event? Event { get; set; }
    public string Title { get; set; } = "";
    public string Body { get; set; } = "";          // plain text; blank lines separate paragraphs
    public StoredImage? Image { get; set; }
    public DateTime? PublishedAt { get; set; }      // null = draft
}

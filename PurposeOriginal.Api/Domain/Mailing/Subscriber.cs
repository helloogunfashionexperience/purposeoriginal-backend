using PurposeOriginal.Api.Domain.Common;
using PurposeOriginal.Api.Domain.Ofe.Events;

namespace PurposeOriginal.Api.Domain.Mailing;

/// <summary>
/// One person on the OFE mailing list (one row per email). Joined only by ticking "Keep me updated" or "Get OFE updates".
/// "Who volunteered in 2027" comes from the Volunteer table, not from here.
/// </summary>
public class Subscriber : BaseEntity
{
    public string Email { get; set; } = "";             // citext, trimmed, unique
    public SubscriberSource Source { get; set; }
    public Guid? SourceEventId { get; set; }
    public Event? SourceEvent { get; set; }
    public DateTime ConsentAt { get; set; }             // last opt-in
    public DateTime? UnsubscribedAt { get; set; }       // null = subscribed
    public string UnsubscribeToken { get; set; } = "";  // unique, random; goes in every mailing's unsubscribe link
}

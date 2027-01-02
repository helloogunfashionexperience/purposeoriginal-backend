using PurposeOriginal.Api.Domain.Common;
using PurposeOriginal.Api.Domain.Ofe.Events;

namespace PurposeOriginal.Api.Domain.Partners;

public enum PartnerEnquiryStatus { New, Contacted, Closed }

/// <summary>"Become a partner" (OFE-06). The partnerships team follows up outside the app.</summary>
public class PartnerEnquiry : BaseEntity
{
    public string Name { get; set; } = "";
    public string Organisation { get; set; } = "";
    public string Email { get; set; } = "";         // citext
    public string? PhoneNumber { get; set; }        // E.164
    public string Message { get; set; } = "";
    public Guid? EventId { get; set; }              // the edition it's about, if sent from an edition page
    public Event? Event { get; set; }
    public PartnerEnquiryStatus Status { get; set; } = PartnerEnquiryStatus.New;
    public Guid? StatusChangedByUserId { get; set; }
    public DateTime? StatusChangedAt { get; set; }
}

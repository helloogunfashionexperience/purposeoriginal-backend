using PurposeOriginal.Api.Domain.Common;
using PurposeOriginal.Api.Domain.Ofe.Events;

namespace PurposeOriginal.Api.Domain.Ofe.Models;

/// <summary>
/// The call for models of one edition. Its open and close dates are the edition's casting dates.
/// One per edition for now (unique EventId), created with the edition. Kept as its own table so a second call
/// (e.g. a kids' runway) only means lifting that rule and moving the dates here.
/// </summary>
public class Casting : BaseEntity
{
    public Guid EventId { get; set; }
    public Event Event { get; set; } = null!;
    public string Title { get; set; } = "";             // "OFE 2027 runway casting"
    public int? MinAge { get; set; }                    // pending with the client; null = no limit
    public int? MaxAge { get; set; }
    public string? SelectedWhatsappUrl { get; set; }    // emailed to selected models (MOD-07); required before selecting anyone
    public List<ModelApplication> Applications { get; set; } = [];
}

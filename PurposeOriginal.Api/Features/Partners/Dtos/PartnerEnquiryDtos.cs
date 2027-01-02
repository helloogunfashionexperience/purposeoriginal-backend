using System.ComponentModel.DataAnnotations;
using PurposeOriginal.Api.Domain.Partners;

namespace PurposeOriginal.Api.Features.Partners.Dtos;

// ---------- Public ----------

/// <summary>"Become a partner". <c>EditionSlug</c>: the edition page it was sent from, if any.</summary>
public sealed record SubmitPartnerEnquiryRequest
{
    [Required, StringLength(150)] public required string Name { get; init; }
    [Required, StringLength(200)] public required string Organisation { get; init; }
    [Required, EmailAddress, StringLength(254)] public required string Email { get; init; }
    [StringLength(30)] public string? PhoneNumber { get; init; }
    [Required, StringLength(3000)] public required string Message { get; init; }
    [StringLength(100)] public string? EditionSlug { get; init; }
    public string? TurnstileToken { get; init; }
}

// ---------- Admin ----------

public sealed record PartnerEnquiryListQuery
{
    public PartnerEnquiryStatus? Status { get; init; }
    public Guid? EditionId { get; init; }
    /// <summary>Matches name, organisation or email.</summary>
    [StringLength(200)] public string? Search { get; init; }
    [Range(1, int.MaxValue)] public int Page { get; init; } = 1;
    [Range(1, 200)] public int PageSize { get; init; } = 50;
}

public sealed record PartnerEnquiryListItemResponse(
    Guid Id, string Name, string Organisation, string Email, string? EditionName, PartnerEnquiryStatus Status, DateTime CreatedAt);

public sealed record PartnerEnquiryResponse(
    Guid Id, string Name, string Organisation, string Email, string? PhoneNumber, string Message,
    Guid? EditionId, string? EditionName, PartnerEnquiryStatus Status,
    string? StatusChangedByName, DateTime? StatusChangedAt, DateTime CreatedAt);

public sealed record UpdatePartnerEnquiryStatusRequest(PartnerEnquiryStatus Status);

using Microsoft.AspNetCore.Mvc;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Partners.Dtos;

namespace PurposeOriginal.Api.Features.Partners;

/// <summary>Admin: "Become a partner" enquiries. The team follows up outside the app and records it here.</summary>
[Route("api/admin/partner-enquiries")]
public sealed class AdminPartnerEnquiriesController(PartnerEnquiryService enquiries) : AdminControllerBase
{
    /// <summary>Newest first. Filter by status (e.g. New) and edition; search name, organisation or email.</summary>
    [HttpGet]
    public Task<PagedResponse<PartnerEnquiryListItemResponse>> List([FromQuery] PartnerEnquiryListQuery query, CancellationToken ct) =>
        enquiries.ListAsync(query, ct);

    [HttpGet("{id:guid}")]
    [ProducesResponseType<PartnerEnquiryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PartnerEnquiryResponse>> Get(Guid id, CancellationToken ct) =>
        Respond(await enquiries.GetAsync(id, ct));

    /// <summary>New, Contacted or Closed. Records who changed it and when.</summary>
    [HttpPut("{id:guid}/status")]
    [ProducesResponseType<PartnerEnquiryResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<PartnerEnquiryResponse>> UpdateStatus(Guid id, UpdatePartnerEnquiryStatusRequest request, CancellationToken ct) =>
        Respond(await enquiries.UpdateStatusAsync(id, request, CurrentUserId, ct));

    private ActionResult<PartnerEnquiryResponse> Respond(ServiceResult<PartnerEnquiryResponse> result) =>
        result.IsSuccess ? Ok(result.Value) : this.ToProblem(result.Error!);
}

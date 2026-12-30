using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Models.Dtos;
using PurposeOriginal.Api.Infrastructure.Abuse;

namespace PurposeOriginal.Api.Features.Ofe.Models;

/// <summary>Public: portfolio uploads for the model form, one file per request, only while the model call is open.</summary>
[ApiController]
[Route("api/ofe/{slug}/files")]
[AllowAnonymous]
[EnableRateLimiting(RateLimitPolicies.PublicForm)]
[Produces("application/json")]
public sealed class FilesController(FileUploadService uploads, IHumanCheck humanCheck) : ControllerBase
{
    /// <summary>
    /// Multipart form with <c>kind</c> (Polaroid, Headshot, FullBody, WalkVideo), <c>file</c> and a fresh
    /// <c>turnstileToken</c>. Photos: JPG, PNG or HEIC up to 10 MB (location data removed; HEIC stored as JPEG).
    /// Walk video: MP4 or MOV up to 100 MB. 413 too large, 415 wrong type, 403 when the model call isn't open.
    /// </summary>
    [HttpPost]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(FileUploadService.MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = FileUploadService.MaxRequestBytes)]
    [ProducesResponseType<UploadedFileResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType<ValidationProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status403Forbidden)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status413PayloadTooLarge)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status415UnsupportedMediaType)]
    public async Task<ActionResult<UploadedFileResponse>> Upload(string slug, [FromForm] UploadFileRequest request, CancellationToken ct)
    {
        if (!await humanCheck.VerifyAsync(request.TurnstileToken, this.RemoteIp(), ct))
            return this.ToProblem(PublicForm.HumanCheckFailed());

        await using var content = request.File.OpenReadStream();
        var result = await uploads.UploadAsync(slug, request.Kind, content, request.File.Length, ct);
        return result.IsSuccess
            ? StatusCode(StatusCodes.Status201Created, result.Value)
            : this.ToProblem(result.Error!);
    }

    /// <summary>Deletes a file that isn't part of a submitted application yet (the applicant replaced a photo).</summary>
    [HttpDelete("{fileId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status404NotFound)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Delete(string slug, Guid fileId, CancellationToken ct)
    {
        var result = await uploads.DeletePendingAsync(slug, fileId, ct);
        return result.IsSuccess ? NoContent() : this.ToProblem(result.Error!);
    }
}

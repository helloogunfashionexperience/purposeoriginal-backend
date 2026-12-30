using System.ComponentModel.DataAnnotations;
using PurposeOriginal.Api.Domain.Files;

namespace PurposeOriginal.Api.Features.Ofe.Models.Dtos;

/// <summary>Multipart form: one file per request, each with a fresh Turnstile token.</summary>
public sealed record UploadFileRequest
{
    public required FileKind Kind { get; init; }
    [Required] public required IFormFile File { get; init; }
    public string? TurnstileToken { get; init; }
}

/// <summary><see cref="ContentType"/> is what was stored, e.g. image/jpeg for a photo sent as HEIC.</summary>
public sealed record UploadedFileResponse(Guid FileId, FileKind Kind, string ContentType, long SizeBytes);

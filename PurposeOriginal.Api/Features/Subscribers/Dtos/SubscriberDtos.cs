using System.ComponentModel.DataAnnotations;

namespace PurposeOriginal.Api.Features.Subscribers.Dtos;

/// <summary>"Get OFE updates" on the public site.</summary>
public sealed record SubscribeRequest
{
    [Required, EmailAddress, StringLength(254)] public required string Email { get; init; }
    public string? TurnstileToken { get; init; }
}

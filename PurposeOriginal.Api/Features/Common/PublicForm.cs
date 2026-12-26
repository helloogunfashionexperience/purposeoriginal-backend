using Microsoft.AspNetCore.Mvc;
using PurposeOriginal.Api.Domain.Ofe.Events;

namespace PurposeOriginal.Api.Features.Common;

/// <summary>Errors shared by the public forms. Each 403 carries a <c>code</c> the frontend can switch on.</summary>
public static class PublicForm
{
    public const string HumanCheckFailedCode = "human_check_failed";
    public const string FormNotOpenCode = "form_not_open";

    public static ServiceError HumanCheckFailed() => ServiceError.Forbidden(
        "We couldn't confirm you're not a robot. Refresh the page and try again.",
        new Dictionary<string, object?> { ["code"] = HumanCheckFailedCode });

    /// <summary>403 with the form's state and dates, so the page can say "Opens 10 Jan" or "Closed".</summary>
    public static ServiceError NotOpen(FormState state, DateTime? opensAt, DateTime? closesAt) => ServiceError.Forbidden(
        state switch
        {
            FormState.ComingSoon => "This form isn't open yet.",
            FormState.OpensSoon => "This form opens soon.",
            FormState.SoldOut => "Sold out.",
            _ => "This form is closed.",
        },
        new Dictionary<string, object?>
        {
            ["code"] = FormNotOpenCode,
            ["state"] = state.ToString(),
            ["opensAt"] = opensAt,
            ["closesAt"] = closesAt,
        });

    public static string? RemoteIp(this ControllerBase controller) =>
        controller.HttpContext.Connection.RemoteIpAddress?.ToString();
}

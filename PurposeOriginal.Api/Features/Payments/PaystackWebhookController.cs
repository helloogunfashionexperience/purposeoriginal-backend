using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace PurposeOriginal.Api.Features.Payments;

/// <summary>
/// Paystack's server calls this when a payment succeeds. Set the URL in the Paystack dashboard
/// (Settings → API keys and webhooks). No rate limit: Paystack retries hourly for 72 hours.
/// </summary>
[ApiController]
[Route("api/payments/paystack/webhook")]
[AllowAnonymous]
public sealed class PaystackWebhookController(PaymentService payments) : ControllerBase
{
    /// <summary>200 for every genuine event (even ones we ignore), 401 for a bad signature, 400 for an unreadable body.</summary>
    [HttpPost]
    [RequestSizeLimit(1_000_000)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> Receive(CancellationToken ct)
    {
        // The signature covers the exact bytes, so read them before anything parses the JSON.
        using var buffer = new MemoryStream();
        await Request.Body.CopyToAsync(buffer, ct);

        var result = await payments.HandleWebhookAsync(
            buffer.ToArray(), Request.Headers["Paystack-Signature"], Request.Headers["x-paystack-signature"], ct);
        return result switch
        {
            WebhookResult.BadSignature => Unauthorized(),
            WebhookResult.BadPayload => BadRequest(),
            _ => Ok(),
        };
    }
}

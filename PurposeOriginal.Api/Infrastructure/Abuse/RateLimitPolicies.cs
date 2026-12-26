using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace PurposeOriginal.Api.Infrastructure.Abuse;

/// <summary>
/// Per-IP rate limits. The IP is the real visitor's because forwarded headers are processed first.
/// Limits per minute come from RateLimits:LoginPerMinute and RateLimits:PublicFormPerMinute.
/// </summary>
public static class RateLimitPolicies
{
    public const string Login = "login";
    public const string PublicForm = "public-form";

    public static void Configure(RateLimiterOptions options, IConfiguration config)
    {
        var loginPerMinute = config.GetValue("RateLimits:LoginPerMinute", 10);
        var publicFormPerMinute = config.GetValue("RateLimits:PublicFormPerMinute", 20);

        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
        options.OnRejected = async (context, ct) =>
        {
            var problems = context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>();
            await problems.WriteAsync(new ProblemDetailsContext
            {
                HttpContext = context.HttpContext,
                ProblemDetails = new ProblemDetails
                {
                    Status = StatusCodes.Status429TooManyRequests,
                    Title = "Too many requests",
                    Detail = "Please wait a minute and try again.",
                },
            });
        };

        options.AddPolicy(Login, ctx => PerIp(ctx, loginPerMinute));
        options.AddPolicy(PublicForm, ctx => PerIp(ctx, publicFormPerMinute));
    }

    private static RateLimitPartition<string> PerIp(HttpContext ctx, int permitPerMinute) =>
        RateLimitPartition.GetFixedWindowLimiter(
            ctx.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = permitPerMinute,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
            });
}

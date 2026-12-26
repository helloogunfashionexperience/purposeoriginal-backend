namespace PurposeOriginal.Api.Infrastructure.Email;

/// <summary>One email, ready to send. <see cref="Id"/> is the queue row's id: send it as the provider's idempotency key where supported.</summary>
public sealed record EmailMessage(Guid Id, string ToEmail, string? ToName, string Subject, string HtmlBody, string TextBody);

/// <summary>
/// The email provider (not chosen yet; must be connected before the model call opens).
/// Throws when the provider refuses or can't be reached; the queue then retries later.
/// </summary>
public interface IEmailSender
{
    Task SendAsync(EmailMessage message, CancellationToken ct = default);
}

/// <summary>
/// Development only: writes the email to the log instead of sending it. Never registered outside Development,
/// and refuses to start in Production, so a real email is never marked Sent by a logger.
/// </summary>
public sealed class LoggingEmailSender : IEmailSender
{
    private readonly ILogger<LoggingEmailSender> _logger;

    public LoggingEmailSender(IHostEnvironment env, ILogger<LoggingEmailSender> logger)
    {
        if (env.IsProduction())
            throw new InvalidOperationException("LoggingEmailSender must not be used in Production.");
        _logger = logger;
    }

    public Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        _logger.LogInformation("Development email {EmailId} to {To}: {Subject}\n{Text}",
            message.Id, message.ToEmail, message.Subject, message.TextBody);
        return Task.CompletedTask;
    }
}

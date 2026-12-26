using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Data;
using PurposeOriginal.Api.Domain.Mailing;

namespace PurposeOriginal.Api.Infrastructure.Email;

/// <summary>Sends due emails from the queue and clears out old sent ones. Called by the jobs (and directly by tests).</summary>
public sealed class OutboundEmailProcessor(AppDbContext db, IEmailSender sender, TimeProvider time, ILogger<OutboundEmailProcessor> logger)
{
    public const int MaxAttempts = 6;

    /// <summary>Wait before the next try, after the 1st, 2nd, ... 5th failure. The 6th failure marks the email Failed.</summary>
    public static readonly TimeSpan[] RetryDelays =
    [
        TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(30), TimeSpan.FromHours(2), TimeSpan.FromHours(12),
    ];

    public static readonly TimeSpan KeepSentFor = TimeSpan.FromDays(30);

    /// <summary>
    /// Sends up to <paramref name="batchSize"/> due Pending emails. Rows are locked with FOR UPDATE SKIP LOCKED for the
    /// whole batch, so two copies of the backend never send the same email. Returns how many rows were processed.
    /// </summary>
    public async Task<int> SendDueAsync(int batchSize = 20, CancellationToken ct = default)
    {
        var now = time.GetUtcNow().UtcDateTime;
        await using var tx = await db.Database.BeginTransactionAsync(ct);

        var due = await db.OutboundEmails
            .FromSql($"""
                SELECT * FROM outbound_emails
                WHERE status = 'Pending' AND next_attempt_at <= {now}
                ORDER BY next_attempt_at
                LIMIT {batchSize}
                FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(ct);

        foreach (var email in due)
        {
            try
            {
                await sender.SendAsync(new EmailMessage(email.Id, email.ToEmail, email.ToName, email.Subject, email.HtmlBody, email.TextBody), ct);
                email.Status = OutboundEmailStatus.Sent;
                email.SentAt = time.GetUtcNow().UtcDateTime;
                email.LastError = null;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                email.Attempts++;
                email.LastError = Truncate($"{ex.GetType().Name}: {ex.Message}", 2000);
                if (email.Attempts >= MaxAttempts)
                {
                    email.Status = OutboundEmailStatus.Failed;
                    logger.LogError(ex, "Email {EmailId} ({Template}) failed {Attempts} times; marked Failed.", email.Id, email.Template, email.Attempts);
                }
                else
                {
                    email.NextAttemptAt = now + RetryDelays[email.Attempts - 1];
                    logger.LogWarning(ex, "Email {EmailId} ({Template}) failed (attempt {Attempts}); retrying at {NextAttemptAt}.",
                        email.Id, email.Template, email.Attempts, email.NextAttemptAt);
                }
            }
        }

        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return due.Count;
    }

    /// <summary>Deletes Sent emails older than 30 days: they hold personal data and aren't needed once delivered.</summary>
    public Task<int> DeleteOldSentAsync(CancellationToken ct = default)
    {
        var cutoff = time.GetUtcNow().UtcDateTime - KeepSentFor;
        return db.OutboundEmails
            .Where(e => e.Status == OutboundEmailStatus.Sent && e.SentAt < cutoff)
            .ExecuteDeleteAsync(ct);
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max];
}

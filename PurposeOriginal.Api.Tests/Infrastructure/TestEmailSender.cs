using System.Collections.Concurrent;
using PurposeOriginal.Api.Infrastructure.Email;

namespace PurposeOriginal.Api.Tests.Infrastructure;

/// <summary>Records sent emails instead of sending them; can be told to fail.</summary>
public sealed class TestEmailSender : IEmailSender
{
    public ConcurrentQueue<EmailMessage> Sent { get; } = new();

    /// <summary>When set, every send throws this message.</summary>
    public string? FailWith { get; set; }

    /// <summary>Slows each send down, so two senders running at once overlap.</summary>
    public TimeSpan Delay { get; set; }

    public async Task SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        if (Delay > TimeSpan.Zero) await Task.Delay(Delay, ct);
        if (FailWith is not null) throw new InvalidOperationException(FailWith);
        Sent.Enqueue(message);
    }

    public void Reset()
    {
        Sent.Clear();
        FailWith = null;
        Delay = TimeSpan.Zero;
    }
}

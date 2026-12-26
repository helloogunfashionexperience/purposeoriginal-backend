using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PurposeOriginal.Api.Data;
using PurposeOriginal.Api.Domain.Mailing;
using PurposeOriginal.Api.Infrastructure.Email;
using PurposeOriginal.Api.Tests.Infrastructure;

namespace PurposeOriginal.Api.Tests.Emails;

[Collection(ApiCollection.Name)]
public class EmailQueueTests(ApiFactory api) : IAsyncLifetime
{
    private static readonly EmailContent Content = new("Application received", "<p>Thanks</p>", "Thanks");

    public async ValueTask InitializeAsync()
    {
        api.Clock.Reset();
        api.Email.Reset();
        await api.WithDbAsync(db => db.OutboundEmails.ExecuteDeleteAsync());
    }

    public ValueTask DisposeAsync()
    {
        api.Clock.Reset();
        api.Email.Reset();
        return ValueTask.CompletedTask;
    }

    private async Task<Guid> QueueAsync(string? to = null)
    {
        Guid id = default;
        await InScopeAsync(async sp =>
        {
            var email = sp.GetRequiredService<EmailQueue>().Enqueue(to ?? $"to-{Guid.NewGuid():N}@example.com", "Ada", EmailTemplate.ModelApplicationReceived, Content);
            await sp.GetRequiredService<AppDbContext>().SaveChangesAsync();
            id = email.Id;
        });
        return id;
    }

    private async Task<int> SendDueAsync()
    {
        var processed = 0;
        await InScopeAsync(async sp => processed = await sp.GetRequiredService<OutboundEmailProcessor>().SendDueAsync());
        return processed;
    }

    private async Task<OutboundEmail> GetAsync(Guid id)
    {
        OutboundEmail e = null!;
        await api.WithDbAsync(async db => e = await db.OutboundEmails.AsNoTracking().SingleAsync(x => x.Id == id));
        return e;
    }

    private async Task InScopeAsync(Func<IServiceProvider, Task> action)
    {
        await using var scope = api.Services.CreateAsyncScope();
        await action(scope.ServiceProvider);
    }

    [Fact]
    public async Task Enqueue_writes_nothing_until_the_callers_save()
    {
        var to = $"nosave-{Guid.NewGuid():N}@example.com";
        await InScopeAsync(sp =>
        {
            sp.GetRequiredService<EmailQueue>().Enqueue(to, null, EmailTemplate.TicketIssued, Content);
            return Task.CompletedTask;   // the form's save never happens (e.g. validation failed)
        });

        await api.WithDbAsync(async db => Assert.False(await db.OutboundEmails.AnyAsync(e => e.ToEmail == to)));
    }

    [Fact]
    public async Task A_due_email_is_sent_once_and_marked_sent()
    {
        var id = await QueueAsync();

        Assert.Equal(1, await SendDueAsync());
        Assert.Equal(0, await SendDueAsync());

        var sent = Assert.Single(api.Email.Sent);
        Assert.Equal(id, sent.Id);   // the row id doubles as the provider's idempotency key
        Assert.Equal("Application received", sent.Subject);
        var row = await GetAsync(id);
        Assert.Equal(OutboundEmailStatus.Sent, row.Status);
        Assert.Equal(TestClock.Default.UtcDateTime, row.SentAt);
    }

    [Fact]
    public async Task A_failure_schedules_a_retry_with_the_error()
    {
        var id = await QueueAsync();
        api.Email.FailWith = "provider down";

        await SendDueAsync();

        var row = await GetAsync(id);
        Assert.Equal(OutboundEmailStatus.Pending, row.Status);
        Assert.Equal(1, row.Attempts);
        Assert.Contains("provider down", row.LastError);
        Assert.Equal(TestClock.Default.UtcDateTime.AddMinutes(1), row.NextAttemptAt);

        // Not retried before it's due; sent once it is.
        api.Email.FailWith = null;
        Assert.Equal(0, await SendDueAsync());
        api.Clock.Set(TestClock.Default.AddMinutes(1));
        Assert.Equal(1, await SendDueAsync());
        Assert.Equal(OutboundEmailStatus.Sent, (await GetAsync(id)).Status);
    }

    [Fact]
    public async Task The_sixth_failure_marks_the_email_failed()
    {
        var id = await QueueAsync();
        api.Email.FailWith = "rejected";

        var now = TestClock.Default;
        for (var attempt = 1; attempt <= OutboundEmailProcessor.MaxAttempts; attempt++)
        {
            api.Clock.Set(now);
            Assert.Equal(1, await SendDueAsync());
            if (attempt < OutboundEmailProcessor.MaxAttempts)
                now += OutboundEmailProcessor.RetryDelays[attempt - 1];
        }

        var row = await GetAsync(id);
        Assert.Equal(OutboundEmailStatus.Failed, row.Status);
        Assert.Equal(6, row.Attempts);

        api.Clock.Set(now.AddDays(1));
        Assert.Equal(0, await SendDueAsync());   // never picked up again
    }

    [Fact]
    public async Task Two_senders_running_at_once_never_send_the_same_email()
    {
        for (var i = 0; i < 6; i++) await QueueAsync();
        api.Email.Delay = TimeSpan.FromMilliseconds(100);

        await Task.WhenAll(SendDueAsync(), SendDueAsync(), SendDueAsync());

        Assert.Equal(6, api.Email.Sent.Count);
        Assert.Equal(6, api.Email.Sent.Select(m => m.Id).Distinct().Count());
    }

    [Fact]
    public async Task Sent_emails_older_than_30_days_are_deleted()
    {
        var old = await QueueAsync();
        await SendDueAsync();
        api.Clock.Set(TestClock.Default.AddDays(20));
        var recent = await QueueAsync();
        await SendDueAsync();
        api.Email.FailWith = "down";
        var pending = await QueueAsync();
        await SendDueAsync();

        api.Clock.Set(TestClock.Default.AddDays(31));
        var deleted = 0;
        await InScopeAsync(async sp => deleted = await sp.GetRequiredService<OutboundEmailProcessor>().DeleteOldSentAsync());

        Assert.Equal(1, deleted);
        await api.WithDbAsync(async db =>
        {
            Assert.False(await db.OutboundEmails.AnyAsync(e => e.Id == old));
            Assert.True(await db.OutboundEmails.AnyAsync(e => e.Id == recent));
            Assert.True(await db.OutboundEmails.AnyAsync(e => e.Id == pending));   // never-sent rows stay
        });
    }
}

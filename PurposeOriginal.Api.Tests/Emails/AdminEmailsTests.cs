using System.Net;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PurposeOriginal.Api.Domain.Mailing;
using PurposeOriginal.Api.Tests.Infrastructure;

namespace PurposeOriginal.Api.Tests.Emails;

[Collection(ApiCollection.Name)]
public class AdminEmailsTests(ApiFactory api) : IAsyncLifetime
{
    private const string Emails = "/api/admin/emails";
    private HttpClient _admin = null!;

    public async ValueTask InitializeAsync()
    {
        api.Clock.Reset();
        _admin = await api.CreateSignedInBrowserAsync();
    }

    public ValueTask DisposeAsync() { api.Clock.Reset(); return ValueTask.CompletedTask; }

    private async Task<OutboundEmail> AddAsync(OutboundEmailStatus status, string? to = null)
    {
        var email = new OutboundEmail
        {
            ToEmail = to ?? $"mail-{Guid.NewGuid():N}@example.com",
            ToName = "Ada",
            Template = EmailTemplate.TicketIssued,
            Subject = "Your OFE ticket",
            HtmlBody = "<p>Secret QR link</p>",
            TextBody = "Secret QR link",
            Status = status,
            Attempts = status == OutboundEmailStatus.Failed ? 6 : 0,
            LastError = status == OutboundEmailStatus.Failed ? "SmtpException: mailbox unavailable" : null,
            NextAttemptAt = TestClock.Default.UtcDateTime,
        };
        await api.WithDbAsync(async db => { db.OutboundEmails.Add(email); await db.SaveChangesAsync(); });
        return email;
    }

    private Task<OutboundEmail> LoadAsync(Guid id) =>
        api.QueryAsync(db => db.OutboundEmails.AsNoTracking().SingleAsync(e => e.Id == id));

    [Fact]
    public async Task Failed_emails_are_listed_with_the_error_but_not_the_body()
    {
        var failed = await AddAsync(OutboundEmailStatus.Failed);
        var sent = await AddAsync(OutboundEmailStatus.Sent);

        var response = await _admin.GetAsync($"{Emails}?search={Uri.EscapeDataString(failed.ToEmail)}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.ReadJsonAsync();
        var item = Assert.Single(body.GetProperty("items").EnumerateArray());
        Assert.Equal(failed.Id, item.GetProperty("id").GetGuid());
        Assert.Equal("Failed", item.GetProperty("status").GetString());
        Assert.Equal(6, item.GetProperty("attempts").GetInt32());
        Assert.Contains("mailbox unavailable", item.GetProperty("lastError").GetString());
        Assert.DoesNotContain("Secret", body.GetRawText());

        var sentList = await (await _admin.GetAsync($"{Emails}?status=Sent&search={Uri.EscapeDataString(sent.ToEmail)}")).ReadJsonAsync();
        Assert.Equal(1, sentList.GetProperty("totalCount").GetInt32());
    }

    [Fact]
    public async Task Retrying_puts_a_failed_email_back_in_the_queue()
    {
        var failed = await AddAsync(OutboundEmailStatus.Failed);
        var pending = await AddAsync(OutboundEmailStatus.Pending);

        var retried = await _admin.PostAsync($"{Emails}/{failed.Id}/retry", null);
        var notFailed = await _admin.PostAsync($"{Emails}/{pending.Id}/retry", null);

        Assert.Equal(HttpStatusCode.OK, retried.StatusCode);
        var saved = await LoadAsync(failed.Id);
        Assert.Equal(OutboundEmailStatus.Pending, saved.Status);
        Assert.Equal(0, saved.Attempts);
        Assert.Equal(TestClock.Default.UtcDateTime, saved.NextAttemptAt);
        Assert.Equal(HttpStatusCode.Conflict, notFailed.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _admin.PostAsync($"{Emails}/{Guid.NewGuid()}/retry", null)).StatusCode);
        Assert.Contains(api.AdminActions.Lines, l => l.Contains("EmailRetried") && l.Contains(failed.Id.ToString()));

        // The sender picks it up on its next run.
        api.Email.Reset();
        await using var scope = api.Services.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<PurposeOriginal.Api.Infrastructure.Email.OutboundEmailProcessor>().SendDueAsync(500);
        Assert.Equal(OutboundEmailStatus.Sent, (await LoadAsync(failed.Id)).Status);
    }

    [Fact]
    public async Task Retry_all_puts_every_failed_email_back()
    {
        var a = await AddAsync(OutboundEmailStatus.Failed);
        var b = await AddAsync(OutboundEmailStatus.Failed);

        var response = await _admin.PostAsync($"{Emails}/retry-failed", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True((await response.ReadJsonAsync()).GetProperty("retried").GetInt32() >= 2);
        Assert.Equal(OutboundEmailStatus.Pending, (await LoadAsync(a.Id)).Status);
        Assert.Equal(OutboundEmailStatus.Pending, (await LoadAsync(b.Id)).Status);
        Assert.Equal(0, await api.QueryAsync(db => db.OutboundEmails.CountAsync(e => e.Status == OutboundEmailStatus.Failed)));
    }

    [Fact]
    public async Task The_email_screens_need_a_session()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await api.CreateBrowser().GetAsync(Emails)).StatusCode);
    }
}

using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Domain.Mailing;
using PurposeOriginal.Api.Domain.Ofe.Tickets;
using PurposeOriginal.Api.Domain.Payments;
using PurposeOriginal.Api.Features.Payments;
using PurposeOriginal.Api.Infrastructure.Payments;
using PurposeOriginal.Api.Tests.Infrastructure;
using static PurposeOriginal.Api.Tests.Infrastructure.TicketTestData;

namespace PurposeOriginal.Api.Tests.Ofe.Tickets;

[Collection(ApiCollection.Name)]
public class TicketOrderTests(ApiFactory api) : IAsyncLifetime
{
    private readonly HttpClient _public = api.CreateBrowser();

    public ValueTask InitializeAsync() { api.Clock.Reset(); api.Paystack.Reset(); return ValueTask.CompletedTask; }
    public ValueTask DisposeAsync() { api.Clock.Reset(); api.Paystack.Reset(); return ValueTask.CompletedTask; }

    private Task<TicketOrder> LoadOrderAsync(string reference) => api.QueryAsync(db => db.TicketOrders.AsNoTracking()
        .Include(o => o.Tickets).Include(o => o.Payments).SingleAsync(o => o.Reference == reference));

    private Task<int> AllocatedAsync(Guid typeId) =>
        api.QueryAsync(db => db.TicketTypes.Where(t => t.Id == typeId).Select(t => t.Allocated).SingleAsync());

    private Task<int> TicketEmailsAsync(string email) =>
        api.QueryAsync(db => db.OutboundEmails.CountAsync(e => e.ToEmail == email && e.Template == EmailTemplate.TicketIssued));

    private async Task<JsonElement> ConfirmationAsync(string reference)
    {
        var response = await _public.GetAsync($"/api/ticket-orders/{reference}");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await response.ReadJsonAsync();
    }

    // ---------- Free ----------

    [Fact]
    public async Task A_free_booking_issues_one_ticket_in_the_attendees_name_and_queues_its_email()
    {
        var edition = await api.CreateEditionAsync();
        var email = NewEmail("free");

        var response = await _public.OrderAsync(edition.Slug, OrderForm(edition.RegularTypeId, email));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.ReadJsonAsync();
        Assert.Equal("Paid", body.GetProperty("status").GetString());
        Assert.False(body.GetProperty("alreadyBooked").GetBoolean());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("authorizationUrl").ValueKind);
        var reference = body.GetProperty("reference").GetString()!;
        Assert.Matches("^[0-9A-F]{32}$", reference);

        var page = await ConfirmationAsync(reference);
        Assert.Equal("Paid", page.GetProperty("status").GetString());
        Assert.Equal("Regular", page.GetProperty("ticketTypeName").GetString());
        var ticket = Assert.Single(page.GetProperty("tickets").EnumerateArray());
        Assert.Equal("Tolu Adeyemi", ticket.GetProperty("holderName").GetString());
        Assert.Equal(1, ticket.GetProperty("number").GetInt32());
        Assert.Equal(1, ticket.GetProperty("of").GetInt32());
        Assert.Matches("^[0-9A-F]{32}$", ticket.GetProperty("qrToken").GetString()!);

        var order = await LoadOrderAsync(reference);
        Assert.Equal(0, order.AmountKobo);
        Assert.Equal("+2348031234567", order.PhoneNumber);
        Assert.Empty(order.Payments);
        Assert.Equal(1, await AllocatedAsync(edition.RegularTypeId));
        Assert.Equal(1, await TicketEmailsAsync(email));
        Assert.DoesNotContain(api.Paystack.Checkouts, c => c.Email == email);
    }

    [Fact]
    public async Task A_free_ticket_is_one_per_order()
    {
        var edition = await api.CreateEditionAsync();

        var response = await _public.OrderAsync(edition.Slug, OrderForm(edition.RegularTypeId, quantity: 2));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotEmpty(await response.FieldErrorsAsync("quantity"));
        Assert.Equal(0, await AllocatedAsync(edition.RegularTypeId));
    }

    [Fact]
    public async Task Booking_free_again_resends_the_ticket_without_revealing_it()
    {
        var edition = await api.CreateEditionAsync();
        var email = NewEmail("again");
        Assert.Equal(HttpStatusCode.Created, (await _public.OrderAsync(edition.Slug, OrderForm(edition.RegularTypeId, email))).StatusCode);

        var again = await _public.OrderAsync(edition.Slug, OrderForm(edition.RegularTypeId, email.ToUpperInvariant()));

        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        var body = await again.ReadJsonAsync();
        Assert.True(body.GetProperty("alreadyBooked").GetBoolean());
        Assert.Equal(JsonValueKind.Null, body.GetProperty("reference").ValueKind);
        Assert.Equal(1, await api.QueryAsync(db => db.TicketOrders.CountAsync(o => o.Email == email)));
        Assert.Equal(2, await TicketEmailsAsync(email));
        Assert.Equal(1, await AllocatedAsync(edition.RegularTypeId));
    }

    [Fact]
    public async Task Ticking_keep_me_updated_adds_the_buyer_to_the_mailing_list()
    {
        var edition = await api.CreateEditionAsync();
        var ticked = NewEmail("ticked");
        var unticked = NewEmail("unticked");

        await _public.OrderAsync(edition.Slug, OrderForm(edition.RegularTypeId, ticked, keepMeUpdated: true));
        await _public.OrderAsync(edition.Slug, OrderForm(edition.RegularTypeId, unticked));

        var subscriber = await api.QueryAsync(db => db.Subscribers.AsNoTracking().SingleAsync(s => s.Email == ticked));
        Assert.Equal(SubscriberSource.Attendee, subscriber.Source);
        Assert.Equal(edition.Id, subscriber.SourceEventId);
        Assert.False(await api.QueryAsync(db => db.Subscribers.AnyAsync(s => s.Email == unticked)));
    }

    // ---------- Which type, and whether it's on sale ----------

    [Fact]
    public async Task An_inactive_type_or_another_editions_type_is_rejected()
    {
        var edition = await api.CreateEditionAsync();
        var other = await api.CreateEditionAsync();
        await api.WithDbAsync(db => db.TicketTypes.Where(t => t.Id == edition.VipTypeId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.IsActive, false)));

        var inactive = await _public.OrderAsync(edition.Slug, OrderForm(edition.VipTypeId));
        var foreign = await _public.OrderAsync(edition.Slug, OrderForm(other.RegularTypeId));

        Assert.Equal(HttpStatusCode.BadRequest, inactive.StatusCode);
        Assert.NotEmpty(await inactive.FieldErrorsAsync("ticketTypeId"));
        Assert.Equal(HttpStatusCode.BadRequest, foreign.StatusCode);
        Assert.Equal(0, await AllocatedAsync(other.RegularTypeId));
    }

    [Fact]
    public async Task Bookings_are_refused_while_registration_is_not_open()
    {
        var edition = await api.CreateEditionAsync(registrationOpen: false);

        var response = await _public.OrderAsync(edition.Slug, OrderForm(edition.RegularTypeId));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal("ComingSoon", (await response.ReadJsonAsync()).GetProperty("state").GetString());
    }

    [Fact]
    public async Task A_sold_out_type_returns_409_and_the_edition_shows_it()
    {
        var edition = await api.CreateEditionAsync(regularQuantity: 1);
        Assert.Equal(HttpStatusCode.Created, (await _public.OrderAsync(edition.Slug, OrderForm(edition.RegularTypeId))).StatusCode);

        var response = await _public.OrderAsync(edition.Slug, OrderForm(edition.RegularTypeId));

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("sold_out", (await response.ReadJsonAsync()).GetProperty("code").GetString());

        var page = await (await _public.GetAsync($"/api/ofe/{edition.Slug}")).ReadJsonAsync();
        var types = page.GetProperty("ticketTypes").EnumerateArray().ToList();
        Assert.Equal(["Regular", "VIP"], types.Select(t => t.GetProperty("name").GetString()));   // cheapest first
        Assert.True(types[0].GetProperty("soldOut").GetBoolean());
        Assert.False(types[1].GetProperty("soldOut").GetBoolean());
        Assert.Equal("Open", page.GetProperty("registration").GetProperty("state").GetString());   // VIP still on sale
    }

    [Fact]
    public async Task Registration_shows_sold_out_when_every_active_type_is()
    {
        var edition = await api.CreateEditionAsync(regularQuantity: 0, vipQuantity: 0);

        var page = await (await _public.GetAsync($"/api/ofe/{edition.Slug}")).ReadJsonAsync();

        Assert.Equal("SoldOut", page.GetProperty("registration").GetProperty("state").GetString());
    }

    [Fact]
    public async Task Parallel_bookings_never_oversell()
    {
        var edition = await api.CreateEditionAsync(vipQuantity: 5);

        var responses = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ =>
            _public.OrderAsync(edition.Slug, OrderForm(edition.VipTypeId))));

        Assert.Equal(5, responses.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(7, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        Assert.Equal(5, await AllocatedAsync(edition.VipTypeId));
        Assert.Equal(5, await api.QueryAsync(db => db.TicketOrders.CountAsync(o => o.TicketTypeId == edition.VipTypeId)));
    }

    // ---------- Paid ----------

    [Fact]
    public async Task A_paid_booking_holds_the_places_and_starts_a_paystack_checkout()
    {
        var edition = await api.CreateEditionAsync();
        var email = NewEmail("vip");

        var response = await _public.OrderAsync(edition.Slug, OrderForm(edition.VipTypeId, email, quantity: 3));

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var body = await response.ReadJsonAsync();
        Assert.Equal("Reserved", body.GetProperty("status").GetString());
        var reference = body.GetProperty("reference").GetString()!;
        Assert.Equal(TestClock.Default.AddMinutes(15).UtcDateTime, body.GetProperty("reservedUntil").GetDateTime().ToUniversalTime());

        var checkout = api.Paystack.LastCheckout(email);
        Assert.Equal($"https://checkout.paystack.test/{checkout.Reference}", body.GetProperty("authorizationUrl").GetString());
        Assert.Equal(3 * OfeTestData.VipPriceKobo, checkout.AmountKobo);
        Assert.Equal($"{ApiFactory.ConfirmationPageBaseUrl}/{reference}", checkout.CallbackUrl);
        Assert.Matches("^PO-[0-9A-F]{24}$", checkout.Reference);
        Assert.NotEqual(reference, checkout.Reference);

        Assert.Equal(3, await AllocatedAsync(edition.VipTypeId));
        var page = await ConfirmationAsync(reference);
        Assert.Equal("Reserved", page.GetProperty("status").GetString());
        Assert.Empty(page.GetProperty("tickets").EnumerateArray());
        Assert.Equal(0, await TicketEmailsAsync(email));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task The_webhook_issues_numbered_tickets_once(bool legacySignature)
    {
        var edition = await api.CreateEditionAsync();
        var email = NewEmail("paid");
        var (reference, payment) = await api.ReservePaidAsync(_public, edition, quantity: 3, email: email);
        var body = ChargeSuccess(payment, (3 * OfeTestData.VipPriceKobo).ToString());   // Paystack may send the amount as a string

        var first = await api.SendWebhookAsync(_public, body, legacySignature);
        var replay = await api.SendWebhookAsync(_public, body, legacySignature);

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        var order = await LoadOrderAsync(reference);
        Assert.Equal(TicketOrderStatus.Paid, order.Status);
        Assert.Null(order.ReviewReason);
        Assert.Equal([1, 2, 3], order.Tickets.Select(t => t.Number).Order());
        Assert.Equal(3, order.Tickets.Select(t => t.QrToken).Distinct().Count());
        Assert.All(order.Tickets, t => Assert.Equal("Tolu Adeyemi", t.HolderName));
        var paid = Assert.Single(order.Payments);
        Assert.Equal(PaymentStatus.Succeeded, paid.Status);
        Assert.NotNull(paid.RawPayload);
        Assert.Equal(1, await TicketEmailsAsync(email));

        var page = await ConfirmationAsync(reference);
        Assert.Equal(3, page.GetProperty("tickets").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, page.GetProperty("reservedUntil").ValueKind);
    }

    [Fact]
    public async Task The_webhook_rejects_a_wrong_or_stale_signature()
    {
        var edition = await api.CreateEditionAsync();
        var (reference, payment) = await api.ReservePaidAsync(_public, edition);
        var body = ChargeSuccess(payment, OfeTestData.VipPriceKobo);

        var unsigned = new HttpRequestMessage(HttpMethod.Post, "/api/payments/paystack/webhook") { Content = new ByteArrayContent(body) };
        var wrongKey = await api.SendWebhookAsync(_public, body, legacy: true, signature: PaystackSignature.Sign(body, "sk_test_someone_else"));
        var stale = await api.SendWebhookAsync(_public, body, signedAt: api.Clock.GetUtcNow().AddMinutes(-10));
        var tampered = await api.SendWebhookAsync(_public, ChargeSuccess(payment, OfeTestData.VipPriceKobo, "USD"),
            signature: PaystackSignature.SignTimestamped(body, ApiFactory.PaystackSigningSecret, api.Clock.GetUtcNow()));

        Assert.Equal(HttpStatusCode.Unauthorized, (await _public.SendAsync(unsigned)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, wrongKey.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, stale.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, tampered.StatusCode);
        Assert.Equal(TicketOrderStatus.Reserved, (await LoadOrderAsync(reference)).Status);
    }

    [Fact]
    public async Task The_webhook_accepts_events_it_has_nothing_to_do_with()
    {
        var unknown = await api.SendWebhookAsync(_public, ChargeSuccess("PO-NOT-OURS", 500_000));
        var otherEvent = await api.SendWebhookAsync(_public, JsonSerializer.SerializeToUtf8Bytes(new { @event = "transfer.success", data = new { } }));
        var garbage = await api.SendWebhookAsync(_public, "not json"u8.ToArray());

        Assert.Equal(HttpStatusCode.OK, unknown.StatusCode);
        Assert.Equal(HttpStatusCode.OK, otherEvent.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, garbage.StatusCode);
    }

    [Fact]
    public async Task A_payment_for_the_wrong_amount_is_flagged_and_issues_nothing()
    {
        var edition = await api.CreateEditionAsync();
        var (reference, payment) = await api.ReservePaidAsync(_public, edition, quantity: 2);

        Assert.Equal(HttpStatusCode.OK, (await api.PayAsync(_public, payment, OfeTestData.VipPriceKobo)).StatusCode);   // half

        var order = await LoadOrderAsync(reference);
        Assert.Equal(TicketOrderStatus.Reserved, order.Status);
        Assert.Empty(order.Tickets);
        Assert.Contains("was due", order.ReviewReason);
    }

    [Fact]
    public async Task The_confirmation_page_checks_with_paystack_before_the_webhook_arrives()
    {
        var edition = await api.CreateEditionAsync();
        var (reference, payment) = await api.ReservePaidAsync(_public, edition, quantity: 2);
        api.Paystack.MarkPaid(payment, 2 * OfeTestData.VipPriceKobo);

        var page = await ConfirmationAsync(reference);

        Assert.Equal("Paid", page.GetProperty("status").GetString());
        Assert.Equal(2, page.GetProperty("tickets").GetArrayLength());

        // The webhook arriving afterwards changes nothing.
        Assert.Equal(HttpStatusCode.OK, (await api.PayAsync(_public, payment, 2 * OfeTestData.VipPriceKobo)).StatusCode);
        var order = await LoadOrderAsync(reference);
        Assert.Equal(2, order.Tickets.Count);
        Assert.Null(order.ReviewReason);
    }

    [Fact]
    public async Task Trying_again_starts_a_new_payment_for_the_same_order()
    {
        var edition = await api.CreateEditionAsync();
        var email = NewEmail("retry");
        var (reference, first) = await api.ReservePaidAsync(_public, edition, email: email);

        var response = await _public.PostAsync($"/api/ticket-orders/{reference}/pay", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var second = api.Paystack.LastCheckout(email);
        Assert.NotEqual(first, second.Reference);
        Assert.Equal($"{ApiFactory.ConfirmationPageBaseUrl}/{reference}", second.CallbackUrl);
        Assert.Equal($"https://checkout.paystack.test/{second.Reference}", (await response.ReadJsonAsync()).GetProperty("authorizationUrl").GetString());

        var order = await LoadOrderAsync(reference);
        Assert.Equal(reference, order.Reference);
        Assert.Equal(PaymentStatus.Abandoned, order.Payments.Single(p => p.Reference == first).Status);
        Assert.Equal(PaymentStatus.Initialized, order.Payments.Single(p => p.Reference == second.Reference).Status);
        Assert.Equal(1, await AllocatedAsync(edition.VipTypeId));

        // The first attempt going through after all is still honoured.
        await api.PayAsync(_public, first, OfeTestData.VipPriceKobo);
        Assert.Equal(TicketOrderStatus.Paid, (await LoadOrderAsync(reference)).Status);
    }

    [Fact]
    public async Task Trying_again_after_a_payment_we_had_not_heard_about_returns_already_paid()
    {
        var edition = await api.CreateEditionAsync();
        var email = NewEmail("hidden");
        var (reference, payment) = await api.ReservePaidAsync(_public, edition, email: email);
        api.Paystack.MarkPaid(payment, OfeTestData.VipPriceKobo);

        var response = await _public.PostAsync($"/api/ticket-orders/{reference}/pay", null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("already_paid", (await response.ReadJsonAsync()).GetProperty("code").GetString());
        Assert.Single(api.Paystack.Checkouts, c => c.Email == email);   // no second charge started
        Assert.Equal(TicketOrderStatus.Paid, (await LoadOrderAsync(reference)).Status);
    }

    [Fact]
    public async Task An_email_can_hold_at_most_ten_paid_tickets_per_edition()
    {
        var edition = await api.CreateEditionAsync();
        var email = NewEmail("many");
        await api.ReservePaidAsync(_public, edition, quantity: 5, email: email);
        await api.ReservePaidAsync(_public, edition, quantity: 5, email: email);

        var eleventh = await _public.OrderAsync(edition.Slug, OrderForm(edition.VipTypeId, email));

        Assert.Equal(HttpStatusCode.BadRequest, eleventh.StatusCode);
        Assert.NotEmpty(await eleventh.FieldErrorsAsync("quantity"));
        Assert.Equal(10, await AllocatedAsync(edition.VipTypeId));
    }

    [Fact]
    public async Task More_than_the_types_maximum_per_order_is_rejected()
    {
        var edition = await api.CreateEditionAsync();

        var response = await _public.OrderAsync(edition.Slug, OrderForm(edition.VipTypeId, quantity: 6));

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotEmpty(await response.FieldErrorsAsync("quantity"));
    }

    [Fact]
    public async Task If_paystack_cannot_start_the_order_is_cancelled_and_the_places_released()
    {
        var edition = await api.CreateEditionAsync();
        var email = NewEmail("down");
        api.Paystack.FailInitialize = true;

        var response = await _public.OrderAsync(edition.Slug, OrderForm(edition.VipTypeId, email, quantity: 2));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var order = await api.QueryAsync(db => db.TicketOrders.AsNoTracking().Include(o => o.Payments).SingleAsync(o => o.Email == email));
        Assert.Equal(TicketOrderStatus.Cancelled, order.Status);
        Assert.Equal(PaymentStatus.Failed, Assert.Single(order.Payments).Status);
        Assert.Equal(0, await AllocatedAsync(edition.VipTypeId));
    }

    [Fact]
    public async Task Without_paystack_settings_paid_tickets_are_unavailable_but_free_ones_work()
    {
        var edition = await api.CreateEditionAsync();
        api.Paystack.IsConfigured = false;

        var paid = await _public.OrderAsync(edition.Slug, OrderForm(edition.VipTypeId));
        var free = await _public.OrderAsync(edition.Slug, OrderForm(edition.RegularTypeId));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, paid.StatusCode);
        Assert.Equal(HttpStatusCode.Created, free.StatusCode);
        Assert.Equal(0, await AllocatedAsync(edition.VipTypeId));
    }

    // ---------- Holds ending ----------

    [Fact]
    public async Task An_unpaid_hold_expires_and_its_places_go_back_on_sale()
    {
        var edition = await api.CreateEditionAsync();
        var (reference, payment) = await api.ReservePaidAsync(_public, edition, quantity: 2);

        api.Clock.Set(TestClock.Default.AddMinutes(14));
        await api.ExpireHoldsAsync();
        Assert.Equal(TicketOrderStatus.Reserved, (await LoadOrderAsync(reference)).Status);

        api.Clock.Set(TestClock.Default.AddMinutes(16));
        await api.ExpireHoldsAsync();

        var order = await LoadOrderAsync(reference);
        Assert.Equal(TicketOrderStatus.Expired, order.Status);
        Assert.Equal(PaymentStatus.Abandoned, order.Payments.Single(p => p.Reference == payment).Status);
        Assert.Equal(0, await AllocatedAsync(edition.VipTypeId));

        var retry = await _public.PostAsync($"/api/ticket-orders/{reference}/pay", null);
        Assert.Equal(HttpStatusCode.Conflict, retry.StatusCode);
        Assert.Equal("hold_ended", (await retry.ReadJsonAsync()).GetProperty("code").GetString());
    }

    [Fact]
    public async Task A_payment_after_the_hold_ended_is_honoured_and_flagged()
    {
        var edition = await api.CreateEditionAsync(vipQuantity: 2);
        var (reference, payment) = await api.ReservePaidAsync(_public, edition, quantity: 2);
        api.Clock.Set(TestClock.Default.AddMinutes(20));
        await api.ExpireHoldsAsync();

        // Someone else takes the released places before the late money arrives.
        await api.ReservePaidAsync(_public, edition, quantity: 2);
        await api.PayAsync(_public, payment, 2 * OfeTestData.VipPriceKobo);

        var order = await LoadOrderAsync(reference);
        Assert.Equal(TicketOrderStatus.Paid, order.Status);
        Assert.Equal(2, order.Tickets.Count);
        Assert.Equal(PaymentService.PaidAfterHoldReason, order.ReviewReason);
        Assert.Equal(4, await AllocatedAsync(edition.VipTypeId));   // oversold on purpose; staff check capacity
    }

    [Fact]
    public async Task Paying_twice_for_one_order_is_flagged_for_a_refund()
    {
        var edition = await api.CreateEditionAsync();
        var (reference, first) = await api.ReservePaidAsync(_public, edition);
        await _public.PostAsync($"/api/ticket-orders/{reference}/pay", null);
        var second = (await LoadOrderAsync(reference)).Payments.Single(p => p.Reference != first).Reference;

        await api.PayAsync(_public, first, OfeTestData.VipPriceKobo);
        await api.PayAsync(_public, second, OfeTestData.VipPriceKobo);

        var order = await LoadOrderAsync(reference);
        Assert.Equal(TicketOrderStatus.Paid, order.Status);
        Assert.Single(order.Tickets);
        Assert.Equal(PaymentService.PaidTwiceReason, order.ReviewReason);
        Assert.All(order.Payments, p => Assert.Equal(PaymentStatus.Succeeded, p.Status));
    }

    [Fact]
    public async Task An_unknown_reference_is_404()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await _public.GetAsync("/api/ticket-orders/NOPE")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _public.PostAsync("/api/ticket-orders/NOPE/pay", null)).StatusCode);
    }
}

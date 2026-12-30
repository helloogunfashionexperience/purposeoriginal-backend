using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Domain.Ofe.Tickets;
using PurposeOriginal.Api.Tests.Infrastructure;
using static PurposeOriginal.Api.Tests.Infrastructure.TicketTestData;

namespace PurposeOriginal.Api.Tests.Ofe.Tickets;

[Collection(ApiCollection.Name)]
public class RefundTests(ApiFactory api) : IAsyncLifetime
{
    private const string Orders = "/api/admin/ofe/ticket-orders";
    private readonly HttpClient _public = api.CreateBrowser();
    private HttpClient _admin = null!;
    private TestEdition _edition = null!;

    public async ValueTask InitializeAsync()
    {
        api.Clock.Reset();
        api.Paystack.Reset();
        _admin = await api.CreateSignedInBrowserAsync();
        _edition = await api.CreateEditionAsync(vipQuantity: 3);
    }

    public ValueTask DisposeAsync() { api.Clock.Reset(); return ValueTask.CompletedTask; }

    private async Task<(string Reference, Guid Id)> BuyVipAsync(int quantity)
    {
        var (reference, payment) = await api.ReservePaidAsync(_public, _edition, quantity);
        await api.PayAsync(_public, payment, quantity * OfeTestData.VipPriceKobo);
        var id = await api.QueryAsync(db => db.TicketOrders.Where(o => o.Reference == reference).Select(o => o.Id).SingleAsync());
        return (reference, id);
    }

    private Task<HttpResponseMessage> RefundAsync(Guid id) =>
        _admin.PostAsJsonAsync($"{Orders}/{id}/refund", new { reason = "Can't attend; refunded in Paystack" });

    private Task<int> AllocatedAsync() =>
        api.QueryAsync(db => db.TicketTypes.Where(t => t.Id == _edition.VipTypeId).Select(t => t.Allocated).SingleAsync());

    [Fact]
    public async Task A_refund_voids_the_tickets_and_puts_the_places_back_on_sale()
    {
        var (reference, id) = await BuyVipAsync(3);
        var qr = await api.QueryAsync(db => db.Tickets.Where(t => t.OrderId == id).Select(t => t.QrToken).FirstAsync());
        Assert.Equal(HttpStatusCode.Conflict, (await _public.OrderAsync(_edition.Slug, OrderForm(_edition.VipTypeId))).StatusCode);   // sold out

        var response = await RefundAsync(id);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.ReadJsonAsync();
        Assert.Equal("Refunded", body.GetProperty("status").GetString());
        Assert.Equal(TestClock.Default.UtcDateTime, body.GetProperty("refundedAt").GetDateTime().ToUniversalTime());
        Assert.Equal("Test Admin", body.GetProperty("refundedByName").GetString());
        Assert.All(body.GetProperty("tickets").EnumerateArray(), t => Assert.Equal("Void", t.GetProperty("status").GetString()));
        Assert.Equal(0, await AllocatedAsync());
        Assert.Contains(api.AdminActions.Lines, l => l.Contains("TicketOrderRefunded") && l.Contains(id.ToString()));

        // The door refuses it, the guest list drops it, the confirmation page stops showing QR codes.
        var scan = await _admin.PostAsJsonAsync("/api/admin/ofe/check-in", new { editionId = _edition.Id, qrToken = qr });
        Assert.Equal(HttpStatusCode.Conflict, scan.StatusCode);
        Assert.Equal("ticket_void", (await scan.ReadJsonAsync()).GetProperty("code").GetString());
        var page = await (await _public.GetAsync($"/api/ticket-orders/{reference}")).ReadJsonAsync();
        Assert.Equal("Refunded", page.GetProperty("status").GetString());
        Assert.Empty(page.GetProperty("tickets").EnumerateArray());

        // The places are on sale again.
        Assert.Equal(HttpStatusCode.Created, (await _public.OrderAsync(_edition.Slug, OrderForm(_edition.VipTypeId))).StatusCode);
    }

    [Fact]
    public async Task Refunding_twice_or_refunding_an_unpaid_or_free_order_is_refused()
    {
        var (_, paid) = await BuyVipAsync(1);
        Assert.Equal(HttpStatusCode.OK, (await RefundAsync(paid)).StatusCode);
        var again = await RefundAsync(paid);
        Assert.Equal(HttpStatusCode.Conflict, again.StatusCode);
        Assert.Equal("already_refunded", (await again.ReadJsonAsync()).GetProperty("code").GetString());

        var (heldRef, _) = await api.ReservePaidAsync(_public, _edition);
        var held = await api.QueryAsync(db => db.TicketOrders.Where(o => o.Reference == heldRef).Select(o => o.Id).SingleAsync());
        Assert.Equal(HttpStatusCode.Conflict, (await RefundAsync(held)).StatusCode);

        var freeRef = (await (await _public.OrderAsync(_edition.Slug, OrderForm(_edition.RegularTypeId))).ReadJsonAsync()).GetProperty("reference").GetString();
        var free = await api.QueryAsync(db => db.TicketOrders.Where(o => o.Reference == freeRef).Select(o => o.Id).SingleAsync());
        Assert.Equal(HttpStatusCode.Conflict, (await RefundAsync(free)).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await RefundAsync(Guid.NewGuid())).StatusCode);
    }

    [Fact]
    public async Task An_order_with_a_checked_in_ticket_cannot_be_refunded_and_nothing_changes()
    {
        var (_, id) = await BuyVipAsync(2);
        var first = await api.QueryAsync(db => db.Tickets.Where(t => t.OrderId == id && t.Number == 1).Select(t => t.Id).SingleAsync());
        Assert.Equal(HttpStatusCode.OK, (await _admin.PostAsJsonAsync("/api/admin/ofe/check-in", new { editionId = _edition.Id, ticketId = first })).StatusCode);

        var response = await RefundAsync(id);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal("ticket_checked_in", (await response.ReadJsonAsync()).GetProperty("code").GetString());
        var order = await api.QueryAsync(db => db.TicketOrders.AsNoTracking().Include(o => o.Tickets).SingleAsync(o => o.Id == id));
        Assert.Equal(TicketOrderStatus.Paid, order.Status);
        Assert.Contains(order.Tickets, t => t.Status == TicketStatus.Valid);   // the void was rolled back
        Assert.Equal(2, await AllocatedAsync());
    }

    [Fact]
    public async Task Refunded_orders_can_be_found_with_the_status_filter()
    {
        var (_, id) = await BuyVipAsync(1);
        await RefundAsync(id);

        var refunded = await (await _admin.GetAsync($"{Orders}?editionId={_edition.Id}&status=Refunded")).ReadJsonAsync();

        Assert.Equal(id, Assert.Single(refunded.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal(JsonValueKind.Null, (await (await _admin.GetAsync($"{Orders}/{id}")).ReadJsonAsync()).GetProperty("reviewReason").ValueKind);
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Domain.Mailing;
using PurposeOriginal.Api.Domain.Ofe.Tickets;
using PurposeOriginal.Api.Tests.Infrastructure;
using static PurposeOriginal.Api.Tests.Infrastructure.TicketTestData;

namespace PurposeOriginal.Api.Tests.Ofe.Tickets;

[Collection(ApiCollection.Name)]
public class AdminTicketsTests(ApiFactory api) : IAsyncLifetime
{
    private const string Types = "/api/admin/ofe/ticket-types";
    private const string Orders = "/api/admin/ofe/ticket-orders";
    private readonly HttpClient _public = api.CreateBrowser();
    private HttpClient _admin = null!;
    private TestEdition _edition = null!;

    public async ValueTask InitializeAsync()
    {
        api.Clock.Reset();
        api.Paystack.Reset();
        _admin = await api.CreateSignedInBrowserAsync();
        _edition = await api.CreateEditionAsync();
    }

    public ValueTask DisposeAsync() { api.Clock.Reset(); return ValueTask.CompletedTask; }

    private async Task<(string Reference, Guid Id)> BookFreeAsync(string? email = null, string firstName = "Tolu")
    {
        var form = OrderForm(_edition.RegularTypeId, email);
        form["firstName"] = firstName;
        var response = await _public.OrderAsync(_edition.Slug, form);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var reference = (await response.ReadJsonAsync()).GetProperty("reference").GetString()!;
        return (reference, await IdOfAsync(reference));
    }

    private async Task<(string Reference, Guid Id)> BuyVipAsync(int quantity, string? email = null)
    {
        var (reference, payment) = await api.ReservePaidAsync(_public, _edition, quantity, email);
        await api.PayAsync(_public, payment, quantity * OfeTestData.VipPriceKobo);
        return (reference, await IdOfAsync(reference));
    }

    private Task<Guid> IdOfAsync(string reference) =>
        api.QueryAsync(db => db.TicketOrders.Where(o => o.Reference == reference).Select(o => o.Id).SingleAsync());

    private Task<List<Ticket>> TicketsOfAsync(Guid orderId) =>
        api.QueryAsync(db => db.Tickets.AsNoTracking().Where(t => t.OrderId == orderId).OrderBy(t => t.Number).ToListAsync());

    private Task<HttpResponseMessage> CheckInAsync(object body) => _admin.PostAsJsonAsync("/api/admin/ofe/check-in", body);

    // ---------- Ticket types ----------

    [Fact]
    public async Task Staff_create_and_edit_ticket_types_with_the_shop_rules()
    {
        var created = await _admin.PostAsJsonAsync(Types, new
        {
            editionId = _edition.Id, name = "Front row", description = "Seats by the runway", priceKobo = 5_000_000, quantity = 20, maxPerOrder = 2,
        });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var id = (await created.ReadJsonAsync()).GetProperty("id").GetGuid();
        Assert.Contains(api.AdminActions.Lines, l => l.Contains("TicketTypeCreated") && l.Contains(id.ToString()));

        var freeTwo = await _admin.PostAsJsonAsync(Types, new { editionId = _edition.Id, name = "Free pair", priceKobo = 0, quantity = 10, maxPerOrder = 2 });
        var tooCheap = await _admin.PostAsJsonAsync(Types, new { editionId = _edition.Id, name = "Cheap", priceKobo = 5_000, quantity = 10, maxPerOrder = 1 });
        var duplicate = await _admin.PostAsJsonAsync(Types, new { editionId = _edition.Id, name = "vip", priceKobo = 10_000, quantity = 10 });
        Assert.Equal(HttpStatusCode.BadRequest, freeTwo.StatusCode);
        Assert.NotEmpty(await freeTwo.FieldErrorsAsync("maxPerOrder"));
        Assert.Equal(HttpStatusCode.BadRequest, tooCheap.StatusCode);
        Assert.NotEmpty(await tooCheap.FieldErrorsAsync("priceKobo"));
        Assert.Equal(HttpStatusCode.Conflict, duplicate.StatusCode);

        var updated = await _admin.PutAsJsonAsync($"{Types}/{id}", new
        {
            name = "Front row", priceKobo = 6_000_000, quantity = 25, maxPerOrder = 2, isActive = false,
        });
        Assert.Equal(HttpStatusCode.OK, updated.StatusCode);
        var body = await updated.ReadJsonAsync();
        Assert.Equal(6_000_000, body.GetProperty("priceKobo").GetInt64());
        Assert.False(body.GetProperty("isActive").GetBoolean());

        // Hidden types stay off the public page.
        var page = await (await _public.GetAsync($"/api/ofe/{_edition.Slug}")).ReadJsonAsync();
        Assert.DoesNotContain(page.GetProperty("ticketTypes").EnumerateArray(), t => t.GetProperty("name").GetString() == "Front row");
    }

    [Fact]
    public async Task The_quantity_cannot_drop_below_the_places_taken()
    {
        await BuyVipAsync(3);

        var response = await _admin.PutAsJsonAsync($"{Types}/{_edition.VipTypeId}", new
        {
            name = "VIP", priceKobo = OfeTestData.VipPriceKobo, quantity = 2, maxPerOrder = 5, isActive = true,
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.NotEmpty(await response.FieldErrorsAsync("quantity"));

        var list = await (await _admin.GetAsync($"{Types}?editionId={_edition.Id}")).ReadJsonAsync();
        var vip = list.EnumerateArray().Single(t => t.GetProperty("id").GetGuid() == _edition.VipTypeId);
        Assert.Equal(3, vip.GetProperty("allocated").GetInt32());
        Assert.Equal(3, vip.GetProperty("sold").GetInt32());
    }

    [Fact]
    public async Task A_type_with_orders_cannot_be_deleted_but_an_unused_one_can()
    {
        await BookFreeAsync();

        Assert.Equal(HttpStatusCode.Conflict, (await _admin.DeleteAsync($"{Types}/{_edition.RegularTypeId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await _admin.DeleteAsync($"{Types}/{_edition.VipTypeId}")).StatusCode);
        Assert.False(await api.QueryAsync(db => db.TicketTypes.AnyAsync(t => t.Id == _edition.VipTypeId)));
    }

    // ---------- Orders ----------

    [Fact]
    public async Task Orders_can_be_listed_filtered_and_searched()
    {
        var (freeRef, _) = await BookFreeAsync(firstName: "Chiamaka");
        var (vipRef, _) = await BuyVipAsync(2);
        var (heldRef, _) = await api.ReservePaidAsync(_public, _edition);

        var all = await (await _admin.GetAsync($"{Orders}?editionId={_edition.Id}")).ReadJsonAsync();
        Assert.Equal(3, all.GetProperty("totalCount").GetInt32());

        var reserved = await (await _admin.GetAsync($"{Orders}?editionId={_edition.Id}&status=Reserved")).ReadJsonAsync();
        Assert.Equal(heldRef, Assert.Single(reserved.GetProperty("items").EnumerateArray()).GetProperty("reference").GetString());

        var vipOnly = await (await _admin.GetAsync($"{Orders}?editionId={_edition.Id}&ticketTypeId={_edition.VipTypeId}&status=Paid")).ReadJsonAsync();
        Assert.Equal(vipRef, Assert.Single(vipOnly.GetProperty("items").EnumerateArray()).GetProperty("reference").GetString());

        var byName = await (await _admin.GetAsync($"{Orders}?editionId={_edition.Id}&search=chiama")).ReadJsonAsync();
        Assert.Equal(freeRef, Assert.Single(byName.GetProperty("items").EnumerateArray()).GetProperty("reference").GetString());

        var byReference = await (await _admin.GetAsync($"{Orders}?editionId={_edition.Id}&search={vipRef[..10].ToLowerInvariant()}")).ReadJsonAsync();
        Assert.Equal(vipRef, Assert.Single(byReference.GetProperty("items").EnumerateArray()).GetProperty("reference").GetString());
    }

    [Fact]
    public async Task Order_detail_shows_tickets_and_payment_attempts_but_no_qr_codes()
    {
        var (_, id) = await BuyVipAsync(2);

        var response = await _admin.GetAsync($"{Orders}/{id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.ReadJsonAsync();
        Assert.Equal("Paid", body.GetProperty("status").GetString());
        Assert.Equal(2, body.GetProperty("tickets").GetArrayLength());
        Assert.Equal("Succeeded", Assert.Single(body.GetProperty("payments").EnumerateArray()).GetProperty("status").GetString());
        Assert.DoesNotContain("qrToken", body.GetRawText(), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Resending_queues_one_email_to_the_orders_own_address()
    {
        var email = NewEmail("resend");
        var (_, paidId) = await BuyVipAsync(1, email);
        var heldId = await IdOfAsync((await api.ReservePaidAsync(_public, _edition)).Reference);

        var resent = await _admin.PostAsync($"{Orders}/{paidId}/resend-email", null);
        var unpaid = await _admin.PostAsync($"{Orders}/{heldId}/resend-email", null);

        Assert.Equal(HttpStatusCode.NoContent, resent.StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, unpaid.StatusCode);
        Assert.Equal(2, await api.QueryAsync(db => db.OutboundEmails.CountAsync(e => e.ToEmail == email && e.Template == EmailTemplate.TicketIssued)));
        Assert.Contains(api.AdminActions.Lines, l => l.Contains("TicketEmailResent") && l.Contains(paidId.ToString()));
    }

    [Fact]
    public async Task Orders_needing_review_can_be_found_and_cleared()
    {
        var (reference, payment) = await api.ReservePaidAsync(_public, _edition);
        await api.PayAsync(_public, payment, 1);   // wrong amount
        var id = await IdOfAsync(reference);

        var flagged = await (await _admin.GetAsync($"{Orders}?editionId={_edition.Id}&needsReview=true")).ReadJsonAsync();
        Assert.Equal(id, Assert.Single(flagged.GetProperty("items").EnumerateArray()).GetProperty("id").GetGuid());

        var cleared = await _admin.PostAsync($"{Orders}/{id}/resolve-review", null);

        Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        Assert.Equal(JsonValueKind.Null, (await cleared.ReadJsonAsync()).GetProperty("reviewReason").ValueKind);
        Assert.Equal(0, (await (await _admin.GetAsync($"{Orders}?editionId={_edition.Id}&needsReview=true")).ReadJsonAsync()).GetProperty("totalCount").GetInt32());
        Assert.Contains(api.AdminActions.Lines, l => l.Contains("TicketOrderReviewResolved") && l.Contains(id.ToString()));
    }

    [Fact]
    public async Task The_orders_export_is_csv_and_logged()
    {
        var email = NewEmail("csv");
        await BuyVipAsync(2, email);

        var response = await _admin.GetAsync($"{Orders}/export.csv?editionId={_edition.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/csv", response.Content.Headers.ContentType?.MediaType);
        var csv = Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync());
        Assert.Contains(email, csv);
        Assert.Contains("40000.00", csv);   // naira
        Assert.Contains(api.AdminActions.Lines, l => l.Contains("TicketOrdersExported") && l.Contains(_edition.Id.ToString()));
    }

    // ---------- Check-in ----------

    [Fact]
    public async Task A_ticket_checks_in_once_by_qr_code()
    {
        var (_, id) = await BuyVipAsync(2);
        var ticket = (await TicketsOfAsync(id))[1];

        var first = await CheckInAsync(new { editionId = _edition.Id, qrToken = ticket.QrToken.ToLowerInvariant() });
        var second = await CheckInAsync(new { editionId = _edition.Id, qrToken = ticket.QrToken });

        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var admitted = await first.ReadJsonAsync();
        Assert.Equal("CheckedIn", admitted.GetProperty("status").GetString());
        Assert.Equal(2, admitted.GetProperty("number").GetInt32());
        Assert.Equal(2, admitted.GetProperty("of").GetInt32());
        Assert.Equal("Test Admin", admitted.GetProperty("checkedInByName").GetString());

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        var refused = await second.ReadJsonAsync();
        Assert.Equal("already_checked_in", refused.GetProperty("code").GetString());
        Assert.Equal("Test Admin", refused.GetProperty("checkedInByName").GetString());

        var saved = (await TicketsOfAsync(id))[1];
        Assert.Equal(TicketStatus.CheckedIn, saved.Status);
        Assert.Equal(TestClock.Default.UtcDateTime, saved.CheckedInAt);
        Assert.NotNull(saved.CheckedInByUserId);
        Assert.Equal(TicketStatus.Valid, (await TicketsOfAsync(id))[0].Status);
    }

    [Fact]
    public async Task Check_in_by_ticket_id_works_and_other_editions_tickets_are_not_found()
    {
        var (_, id) = await BookFreeAsync();
        var ticket = Assert.Single(await TicketsOfAsync(id));
        var other = await api.CreateEditionAsync();

        var wrongEdition = await CheckInAsync(new { editionId = other.Id, qrToken = ticket.QrToken });
        var nothing = await CheckInAsync(new { editionId = _edition.Id });
        var byId = await CheckInAsync(new { editionId = _edition.Id, ticketId = ticket.Id });

        Assert.Equal(HttpStatusCode.NotFound, wrongEdition.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, nothing.StatusCode);
        Assert.Equal(HttpStatusCode.OK, byId.StatusCode);
    }

    [Fact]
    public async Task Unpaid_tickets_cannot_check_in()
    {
        var (reference, _) = await api.ReservePaidAsync(_public, _edition);
        Assert.Empty(await TicketsOfAsync(await IdOfAsync(reference)));

        var response = await CheckInAsync(new { editionId = _edition.Id, qrToken = "0123456789ABCDEF0123456789ABCDEF" });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task The_door_can_search_by_name_email_phone_or_reference()
    {
        var email = NewEmail("door");
        var (reference, _) = await BookFreeAsync(email, firstName: "Oluwaseun");
        await BookFreeAsync(firstName: "Bisi");

        async Task<List<JsonElement>> SearchAsync(string q)
        {
            var response = await _admin.GetAsync($"/api/admin/ofe/check-in/search?editionId={_edition.Id}&q={Uri.EscapeDataString(q)}");
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            return (await response.ReadJsonAsync()).EnumerateArray().ToList();
        }

        Assert.Single(await SearchAsync("oluwa"));
        Assert.Single(await SearchAsync(email));
        Assert.Single(await SearchAsync(reference[..8].ToLowerInvariant()));
        Assert.Equal(2, (await SearchAsync("0803 123 4567")).Count);
        var hit = Assert.Single(await SearchAsync("oluwa"));
        Assert.Equal(reference[..8], hit.GetProperty("orderReference").GetString());   // never the whole reference
        Assert.Equal(HttpStatusCode.BadRequest, (await _admin.GetAsync($"/api/admin/ofe/check-in/search?editionId={_edition.Id}&q=a")).StatusCode);
    }

    [Fact]
    public async Task The_guest_list_has_every_issued_ticket_and_is_logged()
    {
        var (_, vipId) = await BuyVipAsync(2);
        await BookFreeAsync(firstName: "Ada");
        var (held, _) = await api.ReservePaidAsync(_public, _edition, email: NewEmail("unpaid"));
        await CheckInAsync(new { editionId = _edition.Id, ticketId = (await TicketsOfAsync(vipId))[0].Id });

        var response = await _admin.GetAsync($"/api/admin/ofe/guest-list.csv?editionId={_edition.Id}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var lines = Encoding.UTF8.GetString(await response.Content.ReadAsByteArrayAsync())
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        Assert.Equal(1 + 3, lines.Length);   // header + 2 VIP + 1 Regular; the unpaid hold has no tickets
        Assert.Contains(lines, l => l.Contains("1 of 2") && l.Contains("Yes"));
        Assert.Contains(lines, l => l.StartsWith("Ada Adeyemi,"));
        Assert.DoesNotContain(lines, l => l.Contains(held[..8]));
        Assert.Contains(api.AdminActions.Lines, l => l.Contains("GuestListExported") && l.Contains(_edition.Id.ToString()));
    }

    [Fact]
    public async Task Ticket_admin_needs_a_session()
    {
        var visitor = api.CreateBrowser();

        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync($"{Types}?editionId={_edition.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync($"{Orders}?editionId={_edition.Id}")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.PostAsJsonAsync("/api/admin/ofe/check-in", new { editionId = _edition.Id, qrToken = "X" })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await visitor.GetAsync($"/api/admin/ofe/guest-list.csv?editionId={_edition.Id}")).StatusCode);
    }
}

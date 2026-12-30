using Microsoft.Extensions.Options;
using PurposeOriginal.Api.Data;
using PurposeOriginal.Api.Domain.Mailing;
using PurposeOriginal.Api.Domain.Ofe.Events;
using PurposeOriginal.Api.Domain.Ofe.Tickets;
using PurposeOriginal.Api.Infrastructure.Common;
using PurposeOriginal.Api.Infrastructure.Email;
using PurposeOriginal.Api.Infrastructure.Email.Templates;
using PurposeOriginal.Api.Options;

namespace PurposeOriginal.Api.Features.Ofe.Tickets;

/// <summary>Turns an order into tickets and queues the ticket email. Never saves: the caller's save does, atomically.</summary>
public sealed class TicketIssuer(AppDbContext db, EmailQueue emails, TimeProvider time, IOptions<TicketOptions> options)
{
    public void Issue(TicketOrder order, TicketType type, Event edition)
    {
        order.Status = TicketOrderStatus.Paid;
        order.PaidAt = time.GetUtcNow().UtcDateTime;
        order.ReservedUntil = null;
        for (var n = 1; n <= order.Quantity; n++)
        {
            db.Tickets.Add(new Ticket   // explicit Add: see BaseEntity
            {
                OrderId = order.Id,
                Number = n,
                QrToken = SecureTokens.Hex(),
                HolderName = order.FullName,
            });
        }
        QueueEmail(order, type, edition);
    }

    public void QueueEmail(TicketOrder order, TicketType type, Event edition) =>
        emails.Enqueue(order.Email, order.FullName, EmailTemplate.TicketIssued, TicketEmails.TicketIssued(new(
            order.FirstName, edition.Name, edition.StartsAt, edition.Venue, type.Name, order.Quantity,
            order.Reference, options.Value.ConfirmationUrl(order.Reference))));
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PurposeOriginal.Api.Domain.Ofe.Tickets;
using PurposeOriginal.Api.Domain.Payments;

namespace PurposeOriginal.Api.Data.Configurations;

public class TicketTypeConfiguration : IEntityTypeConfiguration<TicketType>
{
    public void Configure(EntityTypeBuilder<TicketType> t)
    {
        t.ToTable("ticket_types", x =>
        {
            x.HasCheckConstraint("ck_ticket_types_price", "price_kobo >= 0");
            x.HasCheckConstraint("ck_ticket_types_quantity", "quantity >= 0 AND allocated >= 0");
            x.HasCheckConstraint("ck_ticket_types_max_per_order", "max_per_order BETWEEN 1 AND 10");
            // Free places are one per person.
            x.HasCheckConstraint("ck_ticket_types_free_one_per_order", "price_kobo > 0 OR max_per_order = 1");
        });

        t.Property(x => x.Name).HasColumnType("citext").HasMaxLength(100);
        t.Property(x => x.Description).HasMaxLength(500);
        t.Ignore(x => x.IsFree);
        t.Ignore(x => x.IsSoldOut);

        t.HasIndex(x => new { x.EventId, x.Name }).IsUnique();
        t.HasOne(x => x.Event).WithMany(e => e.TicketTypes).HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class TicketOrderConfiguration : IEntityTypeConfiguration<TicketOrder>
{
    public void Configure(EntityTypeBuilder<TicketOrder> o)
    {
        o.ToTable("ticket_orders", x =>
        {
            x.HasCheckConstraint("ck_ticket_orders_quantity", "quantity BETWEEN 1 AND 10");
            x.HasCheckConstraint("ck_ticket_orders_amount", "amount_kobo >= 0");
        });

        o.Property(x => x.Reference).HasMaxLength(64);
        o.Property(x => x.FirstName).HasMaxLength(100);
        o.Property(x => x.LastName).HasMaxLength(100);
        o.Property(x => x.Email).HasColumnType("citext").HasMaxLength(254);
        o.Property(x => x.PhoneNumber).HasMaxLength(20);
        o.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        o.Property(x => x.ReviewReason).HasMaxLength(300);
        o.Ignore(x => x.FullName);

        o.HasIndex(x => x.Reference).IsUnique();
        // One free place per email per ticket type (booking again re-sends the ticket instead).
        o.HasIndex(x => new { x.TicketTypeId, x.Email }).IsUnique().HasFilter("amount_kobo = 0")
            .HasDatabaseName("ix_ticket_orders_one_free_per_email");
        // The expiry job's query: Reserved orders whose hold has ended.
        o.HasIndex(x => new { x.Status, x.ReservedUntil });
        o.HasIndex(x => x.Email);

        o.HasOne(x => x.TicketType).WithMany(t => t.Orders).HasForeignKey(x => x.TicketTypeId).OnDelete(DeleteBehavior.Restrict);
        o.HasOne<Domain.Users.User>().WithMany().HasForeignKey(x => x.RefundedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class TicketConfiguration : IEntityTypeConfiguration<Ticket>
{
    public void Configure(EntityTypeBuilder<Ticket> t)
    {
        t.ToTable("tickets");

        t.Property(x => x.QrToken).HasMaxLength(64);
        t.Property(x => x.HolderName).HasMaxLength(201);
        t.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);

        t.HasIndex(x => x.QrToken).IsUnique();
        // Also stops a payment being turned into tickets twice.
        t.HasIndex(x => new { x.OrderId, x.Number }).IsUnique();

        t.HasOne(x => x.Order).WithMany(o => o.Tickets).HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
        t.HasOne<Domain.Users.User>().WithMany().HasForeignKey(x => x.CheckedInByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> p)
    {
        p.ToTable("payments", x => x.HasCheckConstraint("ck_payments_amount", "amount_kobo > 0"));

        p.Property(x => x.Gateway).HasMaxLength(20);
        p.Property(x => x.Reference).HasMaxLength(100);
        p.Property(x => x.Currency).HasMaxLength(3);
        p.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        p.Property(x => x.RawPayload).HasColumnType("jsonb");

        p.HasIndex(x => x.Reference).IsUnique();
        p.HasOne(x => x.Order).WithMany(o => o.Payments).HasForeignKey(x => x.OrderId).OnDelete(DeleteBehavior.Restrict);
    }
}

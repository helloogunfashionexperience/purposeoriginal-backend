using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PurposeOriginal.Api.Domain.Mailing;

namespace PurposeOriginal.Api.Data.Configurations;

public class SubscriberConfiguration : IEntityTypeConfiguration<Subscriber>
{
    public void Configure(EntityTypeBuilder<Subscriber> s)
    {
        s.ToTable("subscribers");

        s.Property(x => x.Email).HasColumnType("citext").HasMaxLength(254);
        s.Property(x => x.Source).HasConversion<string>().HasMaxLength(20);
        s.Property(x => x.UnsubscribeToken).HasMaxLength(64);

        s.HasIndex(x => x.Email).IsUnique();
        s.HasIndex(x => x.UnsubscribeToken).IsUnique();

        s.HasOne(x => x.SourceEvent).WithMany().HasForeignKey(x => x.SourceEventId).OnDelete(DeleteBehavior.SetNull);
    }
}

public class OutboundEmailConfiguration : IEntityTypeConfiguration<OutboundEmail>
{
    public void Configure(EntityTypeBuilder<OutboundEmail> o)
    {
        o.ToTable("outbound_emails");

        o.Property(x => x.ToEmail).HasMaxLength(254);
        o.Property(x => x.ToName).HasMaxLength(200);
        o.Property(x => x.Subject).HasMaxLength(300);
        o.Property(x => x.LastError).HasMaxLength(2000);
        o.Property(x => x.Template).HasConversion<string>().HasMaxLength(50);
        o.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);

        // The send job's query: Pending rows that are due.
        o.HasIndex(x => new { x.Status, x.NextAttemptAt });
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PurposeOriginal.Api.Domain.Ofe.Events;

namespace PurposeOriginal.Api.Data.Configurations;

public class EventConfiguration : IEntityTypeConfiguration<Event>
{
    public void Configure(EntityTypeBuilder<Event> e)
    {
        e.ToTable("events", t =>
        {
            t.HasCheckConstraint("ck_events_ends_after_starts", "ends_at > starts_at");
            AddWindowCheck(t, "volunteering");
            AddWindowCheck(t, "casting");
            AddWindowCheck(t, "registration");
        });

        e.HasIndex(x => x.Slug).IsUnique();
        e.Property(x => x.Slug).HasMaxLength(100);
        e.Property(x => x.Name).HasMaxLength(200);
        e.Property(x => x.Venue).HasMaxLength(300);
        e.Property(x => x.MapUrl).HasMaxLength(2000);
        e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        e.Property(x => x.Theme).HasMaxLength(200);
        e.Property(x => x.Description).HasMaxLength(5000);
        e.Property(x => x.Highlights).HasMaxLength(5000);
        e.Property(x => x.VideoUrl).HasMaxLength(2000);
        e.OwnsOne(x => x.Cover, ImageColumns.Configure);
    }

    /// <summary>A close date needs an open date, and close comes after open.</summary>
    private static void AddWindowCheck(TableBuilder<Event> t, string form) =>
        t.HasCheckConstraint(
            $"ck_events_{form}_window",
            $"{form}_closes_at IS NULL OR ({form}_opens_at IS NOT NULL AND {form}_closes_at > {form}_opens_at)");
}

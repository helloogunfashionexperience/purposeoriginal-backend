using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PurposeOriginal.Api.Domain.Common;
using PurposeOriginal.Api.Domain.Ofe.Content;
using PurposeOriginal.Api.Domain.Partners;

namespace PurposeOriginal.Api.Data.Configurations;

/// <summary>A public image stored as columns on its owner's row (e.g. photo_key, photo_width). The key marks it present.</summary>
public static class ImageColumns
{
    public static void Configure<TOwner>(OwnedNavigationBuilder<TOwner, StoredImage> i) where TOwner : class
    {
        i.Property(x => x.Key).IsRequired().HasMaxLength(300);
        i.Property(x => x.ContentType).IsRequired().HasMaxLength(50);
    }
}

public class ProgrammeItemConfiguration : IEntityTypeConfiguration<ProgrammeItem>
{
    public void Configure(EntityTypeBuilder<ProgrammeItem> p)
    {
        p.ToTable("programme_items", t => t.HasCheckConstraint("ck_programme_items_ends_after_starts", "ends_at IS NULL OR ends_at > starts_at"));
        p.Property(x => x.Title).HasMaxLength(200);
        p.Property(x => x.Description).HasMaxLength(1000);
        p.Property(x => x.Location).HasMaxLength(200);
        p.HasIndex(x => new { x.EventId, x.StartsAt });
        p.HasOne(x => x.Event).WithMany(e => e.ProgrammeItems).HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class EventPersonConfiguration : IEntityTypeConfiguration<EventPerson>
{
    public void Configure(EntityTypeBuilder<EventPerson> p)
    {
        p.ToTable("event_people");
        p.Property(x => x.Name).HasMaxLength(150);
        p.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
        p.Property(x => x.Title).HasMaxLength(200);
        p.Property(x => x.Bio).HasMaxLength(1500);
        p.Property(x => x.LinkUrl).HasMaxLength(2000);
        p.OwnsOne(x => x.Photo, ImageColumns.Configure);
        p.HasIndex(x => new { x.EventId, x.SortOrder });
        p.HasOne(x => x.Event).WithMany(e => e.People).HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class EventSponsorConfiguration : IEntityTypeConfiguration<EventSponsor>
{
    public void Configure(EntityTypeBuilder<EventSponsor> s)
    {
        s.ToTable("event_sponsors");
        s.Property(x => x.Name).HasMaxLength(150);
        s.Property(x => x.Tier).HasMaxLength(50);
        s.Property(x => x.WebsiteUrl).HasMaxLength(2000);
        s.OwnsOne(x => x.Logo, ImageColumns.Configure);
        s.HasIndex(x => new { x.EventId, x.SortOrder });
        s.HasOne(x => x.Event).WithMany(e => e.Sponsors).HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class AnnouncementConfiguration : IEntityTypeConfiguration<Announcement>
{
    public void Configure(EntityTypeBuilder<Announcement> a)
    {
        a.ToTable("announcements");
        a.Property(x => x.Title).HasMaxLength(200);
        a.Property(x => x.Body).HasMaxLength(10000);
        a.OwnsOne(x => x.Image, ImageColumns.Configure);
        a.HasIndex(x => x.PublishedAt);
        a.HasIndex(x => x.EventId);
        a.HasOne(x => x.Event).WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class GalleryAlbumConfiguration : IEntityTypeConfiguration<GalleryAlbum>
{
    public void Configure(EntityTypeBuilder<GalleryAlbum> g)
    {
        g.ToTable("gallery_albums");
        g.Property(x => x.Title).HasMaxLength(150);
        g.Property(x => x.Category).HasConversion<string>().HasMaxLength(30);
        g.HasIndex(x => new { x.EventId, x.SortOrder });
        g.HasOne(x => x.Event).WithMany(e => e.GalleryAlbums).HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class GalleryPhotoConfiguration : IEntityTypeConfiguration<GalleryPhoto>
{
    public void Configure(EntityTypeBuilder<GalleryPhoto> p)
    {
        p.ToTable("gallery_photos");
        p.Property(x => x.Caption).HasMaxLength(300);
        p.Property(x => x.AltText).HasMaxLength(300);
        p.OwnsOne(x => x.Image, ImageColumns.Configure);
        p.Navigation(x => x.Image).IsRequired();
        p.HasIndex(x => new { x.AlbumId, x.SortOrder });
        p.HasOne(x => x.Album).WithMany(a => a.Photos).HasForeignKey(x => x.AlbumId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class PartnerEnquiryConfiguration : IEntityTypeConfiguration<PartnerEnquiry>
{
    public void Configure(EntityTypeBuilder<PartnerEnquiry> p)
    {
        p.ToTable("partner_enquiries");
        p.Property(x => x.Name).HasMaxLength(150);
        p.Property(x => x.Organisation).HasMaxLength(200);
        p.Property(x => x.Email).HasColumnType("citext").HasMaxLength(254);
        p.Property(x => x.PhoneNumber).HasMaxLength(20);
        p.Property(x => x.Message).HasMaxLength(3000);
        p.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        p.HasIndex(x => new { x.Status, x.CreatedAt });
        p.HasOne(x => x.Event).WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
        p.HasOne<Domain.Users.User>().WithMany().HasForeignKey(x => x.StatusChangedByUserId).OnDelete(DeleteBehavior.Restrict);
    }
}

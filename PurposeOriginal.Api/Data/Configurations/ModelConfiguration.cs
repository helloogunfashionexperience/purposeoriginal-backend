using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PurposeOriginal.Api.Domain.Files;
using PurposeOriginal.Api.Domain.Ofe.Models;

namespace PurposeOriginal.Api.Data.Configurations;

public class StoredFileConfiguration : IEntityTypeConfiguration<StoredFile>
{
    public void Configure(EntityTypeBuilder<StoredFile> f)
    {
        f.ToTable("stored_files");

        f.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        f.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
        f.Property(x => x.StorageKey).HasMaxLength(300);
        f.Property(x => x.ContentType).HasMaxLength(100);

        f.HasIndex(x => x.StorageKey).IsUnique();
        // The cleanup job's query: Pending files older than 24 hours.
        f.HasIndex(x => new { x.Status, x.CreatedAt });

        f.HasOne<Domain.Ofe.Events.Event>().WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class CastingConfiguration : IEntityTypeConfiguration<Casting>
{
    public void Configure(EntityTypeBuilder<Casting> c)
    {
        c.ToTable("castings", t =>
            t.HasCheckConstraint("ck_castings_age_range", "min_age IS NULL OR max_age IS NULL OR max_age >= min_age"));

        c.Property(x => x.Title).HasMaxLength(200);
        c.Property(x => x.SelectedWhatsappUrl).HasMaxLength(500);

        // One model call per edition for now: lift this to allow a second call (e.g. a kids' runway).
        c.HasIndex(x => x.EventId).IsUnique();

        c.HasOne(x => x.Event).WithMany(e => e.Castings).HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class ModelApplicationConfiguration : IEntityTypeConfiguration<ModelApplication>
{
    public void Configure(EntityTypeBuilder<ModelApplication> a)
    {
        a.ToTable("model_applications");

        a.Property(x => x.FirstName).HasMaxLength(100);
        a.Property(x => x.LastName).HasMaxLength(100);
        a.Property(x => x.Email).HasColumnType("citext").HasMaxLength(254);
        a.Property(x => x.PhoneNumber).HasMaxLength(20);
        a.Property(x => x.Gender).HasConversion<string>().HasMaxLength(20);
        a.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
        a.Property(x => x.HairLength).HasConversion<string>().HasMaxLength(20);
        a.Property(x => x.ComfortableInHeels).HasConversion<string>().HasMaxLength(10);

        foreach (var cm in new[] { nameof(ModelApplication.HeightCm), nameof(ModelApplication.WeightKg), nameof(ModelApplication.ChestBustCm),
                     nameof(ModelApplication.WaistCm), nameof(ModelApplication.HipsCm), nameof(ModelApplication.ShoulderWidthCm) })
            a.Property(cm).HasPrecision(5, 1);

        a.Property(x => x.ShoeSize).HasMaxLength(30);
        a.Property(x => x.TopSize).HasMaxLength(30);
        a.Property(x => x.BottomSize).HasMaxLength(30);
        a.Property(x => x.DressSize).HasMaxLength(30);
        a.Property(x => x.SubmittedUnits).HasMaxLength(10);
        a.Property(x => x.SkinTone).HasMaxLength(50);
        a.Property(x => x.HairColour).HasMaxLength(50);
        a.Property(x => x.BrandsWorkedWith).HasMaxLength(1000);
        a.Property(x => x.InstagramOrPortfolioUrl).HasMaxLength(500);
        a.Property(x => x.MedicalConditions).HasMaxLength(1000);
        a.Property(x => x.Allergies).HasMaxLength(1000);

        a.HasIndex(x => new { x.CastingId, x.Email }).IsUnique();

        a.HasOne(x => x.Casting).WithMany(c => c.Applications).HasForeignKey(x => x.CastingId).OnDelete(DeleteBehavior.Restrict);

        // Each file belongs to at most one application, and an attached file can't be deleted.
        a.HasOne(x => x.PolaroidFile).WithOne().HasForeignKey<ModelApplication>(x => x.PolaroidFileId).OnDelete(DeleteBehavior.Restrict);
        a.HasOne(x => x.HeadshotFile).WithOne().HasForeignKey<ModelApplication>(x => x.HeadshotFileId).OnDelete(DeleteBehavior.Restrict);
        a.HasOne(x => x.FullBodyFile).WithOne().HasForeignKey<ModelApplication>(x => x.FullBodyFileId).OnDelete(DeleteBehavior.Restrict);
        a.HasOne(x => x.WalkVideoFile).WithOne().HasForeignKey<ModelApplication>(x => x.WalkVideoFileId).OnDelete(DeleteBehavior.Restrict);
    }
}

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PurposeOriginal.Api.Domain.Ofe.Volunteers;

namespace PurposeOriginal.Api.Data.Configurations;

public class VolunteerDepartmentConfiguration : IEntityTypeConfiguration<VolunteerDepartment>
{
    public void Configure(EntityTypeBuilder<VolunteerDepartment> d)
    {
        d.ToTable("volunteer_departments", t =>
            // A team can't be on the public form without a WhatsApp group to send people to.
            t.HasCheckConstraint("ck_volunteer_departments_active_needs_link", "NOT is_active OR whatsapp_url IS NOT NULL"));

        d.Property(x => x.Name).HasColumnType("citext").HasMaxLength(100);
        d.Property(x => x.WhatsappUrl).HasMaxLength(500);

        d.HasIndex(x => new { x.EventId, x.Name }).IsUnique();
        d.HasIndex(x => x.EventId).IsUnique().HasFilter("is_other").HasDatabaseName("ix_volunteer_departments_one_other_per_event");

        d.HasOne(x => x.Event).WithMany(e => e.Departments).HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
    }
}

public class VolunteerConfiguration : IEntityTypeConfiguration<Volunteer>
{
    public void Configure(EntityTypeBuilder<Volunteer> v)
    {
        v.ToTable("volunteers");

        v.Property(x => x.FirstName).HasMaxLength(100);
        v.Property(x => x.LastName).HasMaxLength(100);
        v.Property(x => x.Email).HasColumnType("citext").HasMaxLength(254);
        v.Property(x => x.PhoneNumber).HasMaxLength(20);
        v.Property(x => x.CountryCode).HasMaxLength(2);
        v.Property(x => x.State).HasMaxLength(100);
        v.Property(x => x.City).HasMaxLength(100);
        v.Property(x => x.OtherDepartmentDetails).HasMaxLength(1000);
        v.Property(x => x.Gender).HasConversion<string>().HasMaxLength(20);
        v.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);

        v.HasIndex(x => new { x.EventId, x.Email }).IsUnique();

        v.HasOne(x => x.Event).WithMany().HasForeignKey(x => x.EventId).OnDelete(DeleteBehavior.Restrict);
        // A team with volunteers can't be deleted, only switched off.
        v.HasOne(x => x.Department).WithMany(d => d.Volunteers).HasForeignKey(x => x.DepartmentId).OnDelete(DeleteBehavior.Restrict);
    }
}

using Microsoft.AspNetCore.DataProtection.EntityFrameworkCore;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Domain.Ofe.Content;
using PurposeOriginal.Api.Domain.Partners;
using PurposeOriginal.Api.Domain.Common;
using PurposeOriginal.Api.Domain.Files;
using PurposeOriginal.Api.Domain.Mailing;
using PurposeOriginal.Api.Domain.Payments;
using PurposeOriginal.Api.Domain.Ofe.Events;
using PurposeOriginal.Api.Domain.Ofe.Models;
using PurposeOriginal.Api.Domain.Ofe.Tickets;
using PurposeOriginal.Api.Domain.Ofe.Volunteers;
using PurposeOriginal.Api.Domain.Users;

namespace PurposeOriginal.Api.Data;

/// <summary>
/// The one database context. Identity tables (users, roles) live here too.
/// Only services take this as a dependency (house rule 4).
/// </summary>
public class AppDbContext(DbContextOptions<AppDbContext> options, TimeProvider time)
    : IdentityDbContext<User, Role, Guid>(options), IDataProtectionKeyContext
{
    public DbSet<Event> Events => Set<Event>();
    public DbSet<VolunteerDepartment> VolunteerDepartments => Set<VolunteerDepartment>();
    public DbSet<Volunteer> Volunteers => Set<Volunteer>();
    public DbSet<Subscriber> Subscribers => Set<Subscriber>();
    public DbSet<OutboundEmail> OutboundEmails => Set<OutboundEmail>();
    public DbSet<StoredFile> StoredFiles => Set<StoredFile>();
    public DbSet<Casting> Castings => Set<Casting>();
    public DbSet<ModelApplication> ModelApplications => Set<ModelApplication>();
    public DbSet<TicketType> TicketTypes => Set<TicketType>();
    public DbSet<TicketOrder> TicketOrders => Set<TicketOrder>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<ProgrammeItem> ProgrammeItems => Set<ProgrammeItem>();
    public DbSet<EventPerson> EventPeople => Set<EventPerson>();
    public DbSet<EventSponsor> EventSponsors => Set<EventSponsor>();
    public DbSet<Announcement> Announcements => Set<Announcement>();
    public DbSet<GalleryAlbum> GalleryAlbums => Set<GalleryAlbum>();
    public DbSet<GalleryPhoto> GalleryPhotos => Set<GalleryPhoto>();
    public DbSet<PartnerEnquiry> PartnerEnquiries => Set<PartnerEnquiry>();

    /// <summary>
    /// ASP.NET Data Protection keys (they sign the staff session cookie). Kept in the database so sessions survive
    /// restarts and redeploys, and every copy of the API reads the same cookies.
    /// </summary>
    public DbSet<DataProtectionKey> DataProtectionKeys => Set<DataProtectionKey>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.HasPostgresExtension("citext");
        builder.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        // Shorter Identity table names (snake_case is applied by the naming convention).
        builder.Entity<User>().ToTable("users");
        builder.Entity<Role>().ToTable("roles");
        builder.Entity<Microsoft.AspNetCore.Identity.IdentityUserRole<Guid>>().ToTable("user_roles");
        builder.Entity<Microsoft.AspNetCore.Identity.IdentityUserClaim<Guid>>().ToTable("user_claims");
        builder.Entity<Microsoft.AspNetCore.Identity.IdentityUserLogin<Guid>>().ToTable("user_logins");
        builder.Entity<Microsoft.AspNetCore.Identity.IdentityUserToken<Guid>>().ToTable("user_tokens");
        builder.Entity<Microsoft.AspNetCore.Identity.IdentityRoleClaim<Guid>>().ToTable("role_claims");

        builder.Entity<User>(u =>
        {
            u.Property(x => x.FirstName).HasMaxLength(100);
            u.Property(x => x.LastName).HasMaxLength(100);
        });
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampTimes();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        StampTimes();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    /// <summary>
    /// Marks a row as changed so the next save stamps its UpdatedAt. Needed when only an owned value (e.g. an image)
    /// changed: EF tracks that as its own entry and leaves the owner Unchanged.
    /// </summary>
    public void Touch(BaseEntity entity) => Entry(entity).Property(e => e.UpdatedAt).IsModified = true;

    private void StampTimes()
    {
        var now = time.GetUtcNow().UtcDateTime;
        foreach (var entry in ChangeTracker.Entries())
        {
            switch (entry.Entity)
            {
                case BaseEntity e when entry.State == EntityState.Added:
                    e.CreatedAt = now;
                    e.UpdatedAt = now;
                    break;
                case BaseEntity e when entry.State == EntityState.Modified:
                    e.UpdatedAt = now;
                    break;
                case User u when entry.State == EntityState.Added:
                    u.CreatedAt = now;
                    break;
            }
        }
    }
}

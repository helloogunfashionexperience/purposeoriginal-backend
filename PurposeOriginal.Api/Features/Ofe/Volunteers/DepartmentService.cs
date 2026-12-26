using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Data;
using PurposeOriginal.Api.Domain.Ofe.Volunteers;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Volunteers.Dtos;
using PurposeOriginal.Api.Infrastructure.Common;

namespace PurposeOriginal.Api.Features.Ofe.Volunteers;

/// <summary>Admin: an edition's volunteer teams, their WhatsApp links, and switching them on and off.</summary>
public sealed class DepartmentService(AppDbContext db, IAdminActionLog actionLog)
{
    private static readonly HashSet<string> WhatsappHosts =
        new(["chat.whatsapp.com", "wa.me", "whatsapp.com", "www.whatsapp.com"], StringComparer.OrdinalIgnoreCase);

    public async Task<ServiceResult<IReadOnlyList<DepartmentResponse>>> ListAsync(Guid editionId, CancellationToken ct = default)
    {
        if (!await db.Events.AnyAsync(e => e.Id == editionId, ct))
            return ServiceError.NotFound("Edition");

        var rows = await db.VolunteerDepartments.AsNoTracking()
            .Where(d => d.EventId == editionId)
            .OrderBy(d => d.IsOther).ThenBy(d => d.Name)
            .Select(d => new { Department = d, Count = d.Volunteers.Count })
            .ToListAsync(ct);
        return rows.Select(r => r.Department.ToResponse(r.Count)).ToList();
    }

    public async Task<ServiceResult<DepartmentResponse>> GetAsync(Guid id, CancellationToken ct = default)
    {
        var row = await db.VolunteerDepartments.AsNoTracking()
            .Where(d => d.Id == id)
            .Select(d => new { Department = d, Count = d.Volunteers.Count })
            .FirstOrDefaultAsync(ct);
        return row is null ? ServiceError.NotFound("Team") : row.Department.ToResponse(row.Count);
    }

    public async Task<ServiceResult<DepartmentResponse>> CreateAsync(CreateDepartmentRequest request, CancellationToken ct = default)
    {
        if (!await db.Events.AnyAsync(e => e.Id == request.EditionId, ct))
            return ServiceError.NotFound("Edition");

        var name = request.Name.Trim();
        var (link, error) = Validate(request.WhatsappUrl, request.IsActive);
        if (error is not null) return error;

        if (request.IsOther && await db.VolunteerDepartments.AnyAsync(d => d.EventId == request.EditionId && d.IsOther, ct))
            return ServiceError.Conflict("This edition already has an Other team.");
        if (await db.VolunteerDepartments.AnyAsync(d => d.EventId == request.EditionId && d.Name == name, ct))
            return NameTaken(name);

        var d = new VolunteerDepartment
        {
            EventId = request.EditionId, Name = name, WhatsappUrl = link, IsOther = request.IsOther, IsActive = request.IsActive,
        };
        db.VolunteerDepartments.Add(d);
        if (!await TrySaveAsync(ct)) return NameTaken(name);

        actionLog.Write("TeamCreated", nameof(VolunteerDepartment), d.Id, new { d.EventId, d.Name, d.IsOther, d.IsActive });
        return d.ToResponse(0);
    }

    public async Task<ServiceResult<DepartmentResponse>> UpdateAsync(Guid id, UpdateDepartmentRequest request, CancellationToken ct = default)
    {
        var d = await db.VolunteerDepartments.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (d is null) return ServiceError.NotFound("Team");

        var name = request.Name.Trim();
        var (link, error) = Validate(request.WhatsappUrl, request.IsActive);
        if (error is not null) return error;

        if (name != d.Name && await db.VolunteerDepartments.AnyAsync(x => x.EventId == d.EventId && x.Name == name && x.Id != id, ct))
            return NameTaken(name);

        var linkChanged = link != d.WhatsappUrl;
        d.Name = name;
        d.WhatsappUrl = link;
        d.IsActive = request.IsActive;
        if (!await TrySaveAsync(ct)) return NameTaken(name);

        actionLog.Write("TeamUpdated", nameof(VolunteerDepartment), d.Id, new { d.Name, d.IsActive });
        if (linkChanged)
            actionLog.Write("TeamWhatsappLinkChanged", nameof(VolunteerDepartment), d.Id, new { d.WhatsappUrl });

        var count = await db.Volunteers.CountAsync(v => v.DepartmentId == id, ct);
        return d.ToResponse(count);
    }

    /// <summary>Only a team nobody has joined can be deleted; otherwise switch it off.</summary>
    public async Task<ServiceResult<Success>> DeleteAsync(Guid id, CancellationToken ct = default)
    {
        var d = await db.VolunteerDepartments.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (d is null) return ServiceError.NotFound("Team");
        if (await db.Volunteers.AnyAsync(v => v.DepartmentId == id, ct))
            return HasVolunteers();

        db.VolunteerDepartments.Remove(d);
        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.IsForeignKeyViolation())
        {
            return HasVolunteers();   // someone joined between the check and the delete
        }

        actionLog.Write("TeamDeleted", nameof(VolunteerDepartment), id, new { d.EventId, d.Name });
        return Success.Value;
    }

    // ---------- Helpers ----------

    /// <summary>The link must be an https WhatsApp link; an active team must have one.</summary>
    private static (string? Link, ServiceError? Error) Validate(string? whatsappUrl, bool isActive)
    {
        var link = string.IsNullOrWhiteSpace(whatsappUrl) ? null : whatsappUrl.Trim();
        if (link is not null &&
            (!Uri.TryCreate(link, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps || !WhatsappHosts.Contains(uri.Host)))
            return (null, ServiceError.Validation("whatsappUrl", "Paste the group's WhatsApp invite link, e.g. https://chat.whatsapp.com/…"));
        if (isActive && link is null)
            return (null, ServiceError.Validation("whatsappUrl", "Add the team's WhatsApp group link before switching it on."));
        return (link, null);
    }

    private static ServiceError NameTaken(string name) =>
        ServiceError.Conflict($"This edition already has a team called \"{name}\".");

    private static ServiceError HasVolunteers() =>
        ServiceError.Conflict("Volunteers have joined this team, so it can't be deleted. Switch it off instead.");

    private async Task<bool> TrySaveAsync(CancellationToken ct)
    {
        try
        {
            await db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            return false;
        }
    }
}

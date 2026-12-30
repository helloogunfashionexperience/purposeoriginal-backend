using Microsoft.EntityFrameworkCore;
using PurposeOriginal.Api.Data;
using PurposeOriginal.Api.Domain.Ofe.Models;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Models.Dtos;
using PurposeOriginal.Api.Infrastructure.Common;

namespace PurposeOriginal.Api.Features.Ofe.Models;

/// <summary>
/// Admin: an edition's model call (age range and the selected-models WhatsApp link). Its open and close dates are the
/// edition's casting dates, set on the Editions screen.
/// </summary>
public sealed class CastingService(AppDbContext db, IAdminActionLog actionLog)
{
    public async Task<ServiceResult<CastingResponse>> GetForEditionAsync(Guid editionId, CancellationToken ct = default)
    {
        var row = await db.Castings.AsNoTracking()
            .Where(c => c.EventId == editionId)
            .Select(c => new { Casting = c, Count = c.Applications.Count })
            .FirstOrDefaultAsync(ct);
        return row is null ? ServiceError.NotFound("Casting") : ToResponse(row.Casting, row.Count);
    }

    public async Task<ServiceResult<CastingResponse>> UpdateAsync(Guid id, UpdateCastingRequest request, CancellationToken ct = default)
    {
        var c = await db.Castings.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (c is null) return ServiceError.NotFound("Casting");

        var errors = new Dictionary<string, string[]>();
        if (request.MinAge is { } min && request.MaxAge is { } max && max < min)
            errors["maxAge"] = ["The maximum age can't be below the minimum age."];
        if (!WhatsappLinks.TryClean(request.SelectedWhatsappUrl, out var link))
            errors["selectedWhatsappUrl"] = [WhatsappLinks.Message];
        if (errors.Count > 0) return ServiceError.Validation(errors);

        var linkChanged = link != c.SelectedWhatsappUrl;
        c.Title = request.Title.Trim();
        c.MinAge = request.MinAge;
        c.MaxAge = request.MaxAge;
        c.SelectedWhatsappUrl = link;
        await db.SaveChangesAsync(ct);

        actionLog.Write("CastingUpdated", nameof(Casting), c.Id, new { c.Title, c.MinAge, c.MaxAge });
        if (linkChanged)
            actionLog.Write("CastingWhatsappLinkChanged", nameof(Casting), c.Id, new { c.SelectedWhatsappUrl });

        var count = await db.ModelApplications.CountAsync(a => a.CastingId == id, ct);
        return ToResponse(c, count);
    }

    private static CastingResponse ToResponse(Casting c, int applications) =>
        new(c.Id, c.EventId, c.Title, c.MinAge, c.MaxAge, c.SelectedWhatsappUrl, applications);
}

using PurposeOriginal.Api.Domain.Ofe.Events;

namespace PurposeOriginal.Api.Features.Ofe.Events;

/// <summary>
/// Works out a public form's state from its dates. One rule for all three forms; it drives the public buttons (OFE-02)
/// and guards every public POST.
/// </summary>
public static class FormSchedule
{
    public static FormState GetState(DateTime? opensAt, DateTime? closesAt, DateTime eventEndsAt, DateTime now, bool soldOut = false)
    {
        if (now >= eventEndsAt) return FormState.Closed;          // never open after the event ends
        if (opensAt is null) return FormState.ComingSoon;          // no date decided yet
        if (now < opensAt) return FormState.OpensSoon;             // "Opens 10 Jan"
        if (closesAt is not null && now >= closesAt) return FormState.Closed;
        if (soldOut) return FormState.SoldOut;
        return FormState.Open;
    }

    public static (DateTime? OpensAt, DateTime? ClosesAt) GetWindow(Event e, OfeForm form) => form switch
    {
        OfeForm.Volunteering => (e.VolunteeringOpensAt, e.VolunteeringClosesAt),
        OfeForm.Casting => (e.CastingOpensAt, e.CastingClosesAt),
        OfeForm.Registration => (e.RegistrationOpensAt, e.RegistrationClosesAt),
        _ => throw new ArgumentOutOfRangeException(nameof(form)),
    };

    public static FormState GetState(Event e, OfeForm form, DateTime now, bool soldOut = false)
    {
        var (opens, closes) = GetWindow(e, form);
        return GetState(opens, closes, e.EndsAt, now, soldOut);
    }
}

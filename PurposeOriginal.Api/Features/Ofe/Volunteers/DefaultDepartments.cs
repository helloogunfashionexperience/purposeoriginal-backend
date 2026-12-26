using PurposeOriginal.Api.Domain.Ofe.Volunteers;

namespace PurposeOriginal.Api.Features.Ofe.Volunteers;

/// <summary>
/// The teams every new edition starts with. They start switched off with no WhatsApp link: staff add each group's
/// link and switch the team on from the Volunteer teams screen.
/// </summary>
public static class DefaultDepartments
{
    public static readonly string[] Named = ["Media", "Protocol", "Ushering", "Backstage support"];
    public const string Other = "Other";

    public static List<VolunteerDepartment> Create() =>
    [
        .. Named.Select(name => new VolunteerDepartment { Name = name }),
        new VolunteerDepartment { Name = Other, IsOther = true },
    ];
}

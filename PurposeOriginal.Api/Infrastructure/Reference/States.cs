namespace PurposeOriginal.Api.Infrastructure.Reference;

/// <summary>
/// States per country for the location dropdowns. P1: Nigeria only (36 states + FCT).
/// Country and state are stored as plain text, so adding a country here needs no migration.
/// </summary>
public static class States
{
    private static readonly Dictionary<string, string[]> ByCountry = new(StringComparer.OrdinalIgnoreCase)
    {
        ["NG"] =
        [
            "Abia", "Adamawa", "Akwa Ibom", "Anambra", "Bauchi", "Bayelsa", "Benue", "Borno", "Cross River", "Delta",
            "Ebonyi", "Edo", "Ekiti", "Enugu", "Federal Capital Territory", "Gombe", "Imo", "Jigawa", "Kaduna", "Kano",
            "Katsina", "Kebbi", "Kogi", "Kwara", "Lagos", "Nasarawa", "Niger", "Ogun", "Ondo", "Osun", "Oyo", "Plateau",
            "Rivers", "Sokoto", "Taraba", "Yobe", "Zamfara",
        ],
    };

    public static bool IsSupportedCountry(string? countryCode) =>
        countryCode is not null && ByCountry.ContainsKey(countryCode);

    public static IReadOnlyList<string>? For(string? countryCode) =>
        countryCode is not null && ByCountry.TryGetValue(countryCode, out var states) ? states : null;

    /// <summary>The state's name as listed (so "lagos" is stored as "Lagos"), or null if it isn't in the list.</summary>
    public static string? Find(string? countryCode, string? state)
    {
        if (string.IsNullOrWhiteSpace(state)) return null;
        var trimmed = state.Trim();
        return For(countryCode)?.FirstOrDefault(s => string.Equals(s, trimmed, StringComparison.OrdinalIgnoreCase));
    }
}

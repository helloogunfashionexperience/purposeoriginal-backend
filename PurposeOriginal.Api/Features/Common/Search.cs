namespace PurposeOriginal.Api.Features.Common;

public static class Search
{
    /// <summary>A "contains" pattern for ILIKE with \ as the escape character, so % and _ typed by staff match literally.</summary>
    public static string LikePattern(string term) =>
        $"%{term.Replace(@"\", @"\\").Replace("%", @"\%").Replace("_", @"\_")}%";
}

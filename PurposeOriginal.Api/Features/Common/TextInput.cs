namespace PurposeOriginal.Api.Features.Common;

public static class TextInput
{
    /// <summary>Trims; blank becomes null, so an optional field sent as "" clears it.</summary>
    public static string? Clean(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}

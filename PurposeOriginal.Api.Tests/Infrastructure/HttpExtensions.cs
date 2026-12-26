using System.Net.Http.Json;
using System.Text.Json;

namespace PurposeOriginal.Api.Tests.Infrastructure;

public static class HttpExtensions
{
    public static async Task<JsonElement> ReadJsonAsync(this HttpResponseMessage response) =>
        await response.Content.ReadFromJsonAsync<JsonElement>();

    /// <summary>The validation error messages for one field of a ValidationProblemDetails response.</summary>
    public static async Task<string[]> FieldErrorsAsync(this HttpResponseMessage response, string field)
    {
        var json = await response.ReadJsonAsync();
        if (!json.TryGetProperty("errors", out var errors)) return [];
        foreach (var property in errors.EnumerateObject())
            if (string.Equals(property.Name, field, StringComparison.OrdinalIgnoreCase))
                return property.Value.EnumerateArray().Select(e => e.GetString() ?? "").ToArray();
        return [];
    }
}

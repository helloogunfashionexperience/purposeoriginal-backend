using System.Net.Http.Json;
using System.Runtime.CompilerServices;
using System.Text.Json;

namespace PurposeOriginal.Api.Tests.Infrastructure;

public static class HttpExtensions
{
    // The body can only be read once, so each response's parsed body is kept for further reads.
    private static readonly ConditionalWeakTable<HttpResponseMessage, StrongBox<JsonElement>> Bodies = new();

    public static async Task<JsonElement> ReadJsonAsync(this HttpResponseMessage response)
    {
        if (Bodies.TryGetValue(response, out var cached)) return cached.Value;
        var json = await response.Content.ReadFromJsonAsync<JsonElement>();
        Bodies.AddOrUpdate(response, new StrongBox<JsonElement>(json));
        return json;
    }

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

namespace PurposeOriginal.Api.Infrastructure.Storage;

/// <summary>Private file storage. Keys are paths like "ofe/{eventId}/headshot/{fileId}.jpg", never URLs.</summary>
public interface IFileStorage
{
    Task SaveAsync(string key, Stream content, string contentType, CancellationToken ct = default);

    /// <summary>Deletes the object; succeeds if it's already gone.</summary>
    Task DeleteAsync(string key, CancellationToken ct = default);

    /// <summary>A link that lets whoever holds it read the file until it expires. Made fresh for every request.</summary>
    Uri GetReadUrl(string key, string contentType, TimeSpan lifetime);
}

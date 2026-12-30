using PurposeOriginal.Api.Domain.Common;

namespace PurposeOriginal.Api.Domain.Files;

/// <summary>
/// One uploaded file in private storage (R2; local disk in development). The row is created only after the file is
/// stored. Staff view files through short-lived signed links, never a public URL.
/// </summary>
public class StoredFile : BaseEntity
{
    public Guid EventId { get; set; }                   // the edition it was uploaded for
    public FileKind Kind { get; set; }
    public string StorageKey { get; set; } = "";        // path in the bucket, never a URL
    public string ContentType { get; set; } = "";       // as stored, e.g. image/jpeg after HEIC conversion
    public long SizeBytes { get; set; }
    public FileStatus Status { get; set; } = FileStatus.Pending;
}

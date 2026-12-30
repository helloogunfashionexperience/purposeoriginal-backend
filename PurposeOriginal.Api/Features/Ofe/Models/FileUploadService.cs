using ImageMagick;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PurposeOriginal.Api.Data;
using PurposeOriginal.Api.Domain.Files;
using PurposeOriginal.Api.Domain.Ofe.Events;
using PurposeOriginal.Api.Features.Common;
using PurposeOriginal.Api.Features.Ofe.Events;
using PurposeOriginal.Api.Features.Ofe.Models.Dtos;
using PurposeOriginal.Api.Infrastructure.Storage;
using PurposeOriginal.Api.Options;

namespace PurposeOriginal.Api.Features.Ofe.Models;

/// <summary>
/// Model portfolio uploads, one file per request. Checks the real type from the bytes and the size, cleans photos
/// (location data removed, HEIC → JPEG, re-encoded), stores the file, then records it as Pending. Pending files become
/// Attached when an application is submitted; unused ones are deleted after 24 hours.
/// </summary>
public sealed class FileUploadService(
    AppDbContext db,
    IFileStorage storage,
    TimeProvider time,
    IOptions<StorageOptions> options,
    ILogger<FileUploadService> logger)
{
    public const long MaxPhotoBytes = 10 * 1024 * 1024;
    public const long MaxVideoBytes = 100 * 1024 * 1024;
    /// <summary>Request size limit on the upload endpoint: the largest file plus room for the form fields.</summary>
    public const long MaxRequestBytes = 110 * 1024 * 1024;
    public static readonly TimeSpan PendingLifetime = TimeSpan.FromHours(24);

    /// <summary>
    /// A submit only accepts uploads younger than this: an hour less than the cleanup's 24 hours, so the cleanup job
    /// can never delete a file that is being attached at that moment.
    /// </summary>
    public static readonly TimeSpan UsableFor = PendingLifetime - TimeSpan.FromHours(1);

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    /// <summary>
    /// Stores one file for the edition's model call. <paramref name="content"/> must be seekable (ASP.NET buffers
    /// uploaded form files, so it is).
    /// </summary>
    public async Task<ServiceResult<UploadedFileResponse>> UploadAsync(
        string slug, FileKind kind, Stream content, long length, CancellationToken ct = default)
    {
        var edition = await db.Events.AsNoTracking()
            .FirstOrDefaultAsync(e => e.Slug == slug && e.Status == EventStatus.Published, ct);
        if (edition is null) return ServiceError.NotFound("Edition");

        var state = FormSchedule.GetState(edition, OfeForm.Casting, Now);
        if (state != FormState.Open)
            return PublicForm.NotOpen(state, edition.CastingOpensAt, edition.CastingClosesAt);

        if (!Enum.IsDefined(kind))
            return ServiceError.Validation("kind", "Choose Polaroid, Headshot, FullBody or WalkVideo.");
        if (length <= 0)
            return ServiceError.Validation("file", "Choose a file to upload.");

        var isPhoto = kind.IsPhoto();
        if (length > (isPhoto ? MaxPhotoBytes : MaxVideoBytes))
            return ServiceError.PayloadTooLarge(isPhoto ? "Photos can be up to 10 MB." : "The walk video can be up to 100 MB.");

        var header = new byte[FileTypeDetector.HeaderLength];
        var read = await content.ReadAtLeastAsync(header, header.Length, throwOnEndOfStream: false, ct);
        content.Position = 0;
        var type = FileTypeDetector.Detect(header.AsSpan(0, read));

        var allowed = isPhoto
            ? type is DetectedFileType.Jpeg or DetectedFileType.Png or DetectedFileType.Heic
            : type is DetectedFileType.Mp4 or DetectedFileType.QuickTime;
        if (!allowed)
            return ServiceError.UnsupportedMediaType(isPhoto ? "Photos must be JPG, PNG or HEIC." : "The walk video must be MP4 or MOV.");

        var storedAs = type!.Value;
        Stream toStore = content;
        MemoryStream? processed = null;
        try
        {
            if (isPhoto)
            {
                try
                {
                    (processed, storedAs) = await PhotoProcessor.ProcessAsync(content, storedAs, ct);
                    toStore = processed;
                }
                catch (MagickException ex)
                {
                    logger.LogInformation(ex, "Rejected an unreadable {Kind} upload.", kind);
                    return ServiceError.UnsupportedMediaType("We couldn't read this photo. Try another file.");
                }
            }

            var file = new StoredFile
            {
                EventId = edition.Id,
                Kind = kind,
                ContentType = storedAs.ContentType(),
                SizeBytes = toStore.Length,
            };
            file.StorageKey = $"ofe/{edition.Id}/{kind.ToString().ToLowerInvariant()}/{file.Id}{storedAs.Extension()}";

            // Store first, record second: a row never points at a missing file.
            await storage.SaveAsync(file.StorageKey, toStore, file.ContentType, ct);
            db.StoredFiles.Add(file);
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch
            {
                await DeleteQuietlyAsync(file.StorageKey);
                throw;
            }

            return new UploadedFileResponse(file.Id, file.Kind, file.ContentType, file.SizeBytes);
        }
        finally
        {
            processed?.Dispose();
        }
    }

    /// <summary>Deletes a Pending file (a photo replaced before submitting). A file in a submitted application can't be deleted.</summary>
    public async Task<ServiceResult<Success>> DeletePendingAsync(string slug, Guid fileId, CancellationToken ct = default)
    {
        var file = await db.StoredFiles
            .Where(f => f.Id == fileId)
            .Join(db.Events.Where(e => e.Slug == slug && e.Status == EventStatus.Published), f => f.EventId, e => e.Id, (f, _) => f)
            .FirstOrDefaultAsync(ct);
        if (file is null) return ServiceError.NotFound("File");
        if (file.Status != FileStatus.Pending)
            return ServiceError.Conflict("This file is part of a submitted application and can't be deleted.");

        await storage.DeleteAsync(file.StorageKey, ct);
        db.StoredFiles.Remove(file);
        await db.SaveChangesAsync(ct);
        return Success.Value;
    }

    /// <summary>
    /// Phase 1 of a submit (read-only): each id exists, is the expected kind, is still Pending and belongs to this
    /// edition. Returns the files (tracked, so phase 2 can mark them Attached) or field errors keyed like the request.
    /// </summary>
    public async Task<(IReadOnlyDictionary<FileKind, StoredFile> Files, Dictionary<string, string[]> Errors)> VerifyAsync(
        Guid eventId, IReadOnlyDictionary<FileKind, (Guid Id, string Field)> wanted, CancellationToken ct = default)
    {
        var ids = wanted.Values.Select(w => w.Id).ToList();
        var found = await db.StoredFiles.Where(f => ids.Contains(f.Id)).ToDictionaryAsync(f => f.Id, ct);

        var files = new Dictionary<FileKind, StoredFile>();
        var errors = new Dictionary<string, string[]>();
        foreach (var (kind, (id, field)) in wanted)
        {
            if (!found.TryGetValue(id, out var file) || file.EventId != eventId)
                errors[field] = ["This file wasn't found. Upload it again."];
            else if (file.Kind != kind)
                errors[field] = [$"This file was uploaded as {file.Kind}, not {kind}."];
            else if (file.Status != FileStatus.Pending)
                errors[field] = ["This file is already part of a submitted application. Upload it again."];
            else if (file.CreatedAt < Now - UsableFor)
                errors[field] = ["This upload has expired. Upload it again."];
            else
                files[kind] = file;
        }
        return (files, errors);
    }

    /// <summary>A short-lived link for staff to view the file.</summary>
    public FileLinkResponse GetViewLink(StoredFile file, out DateTime expiresAt)
    {
        var lifetime = TimeSpan.FromMinutes(options.Value.ViewLinkMinutes);
        expiresAt = Now + lifetime;
        return new FileLinkResponse(file.Id, file.ContentType, file.SizeBytes, storage.GetReadUrl(file.StorageKey, file.ContentType, lifetime).ToString());
    }

    /// <summary>
    /// Deletes Pending files older than 24 hours (abandoned applications): the stored object first, then the row.
    /// A file whose object can't be deleted keeps its row and is retried next run. Returns how many were deleted.
    /// </summary>
    public async Task<int> DeleteStalePendingAsync(CancellationToken ct = default)
    {
        var cutoff = Now - PendingLifetime;
        var deleted = 0;
        while (true)
        {
            var batch = await db.StoredFiles
                .Where(f => f.Status == FileStatus.Pending && f.CreatedAt < cutoff)
                .OrderBy(f => f.CreatedAt)
                .Take(100)
                .ToListAsync(ct);
            if (batch.Count == 0) return deleted;

            var failed = 0;
            foreach (var file in batch)
            {
                try
                {
                    await storage.DeleteAsync(file.StorageKey, ct);
                    db.StoredFiles.Remove(file);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    failed++;
                    logger.LogWarning(ex, "Couldn't delete stored file {FileId}; will retry next run.", file.Id);
                }
            }

            try
            {
                deleted += await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException ex) when (ex.IsForeignKeyViolation())
            {
                // A file was attached to an application between the query and the delete: leave it alone.
                db.ChangeTracker.Clear();
                logger.LogInformation("A stale file was attached meanwhile; skipped.");
                return deleted;
            }

            if (failed == batch.Count) return deleted;   // storage is down: try again next hour
            db.ChangeTracker.Clear();
        }
    }

    private async Task DeleteQuietlyAsync(string key)
    {
        try
        {
            await storage.DeleteAsync(key);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Couldn't delete orphaned stored object {Key}.", key);
        }
    }
}

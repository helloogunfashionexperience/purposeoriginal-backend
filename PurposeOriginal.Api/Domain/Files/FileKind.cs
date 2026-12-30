namespace PurposeOriginal.Api.Domain.Files;

/// <summary>What an uploaded file is for. One of each per model application.</summary>
public enum FileKind { Polaroid, Headshot, FullBody, WalkVideo }

public static class FileKinds
{
    public static bool IsPhoto(this FileKind kind) => kind != FileKind.WalkVideo;
}

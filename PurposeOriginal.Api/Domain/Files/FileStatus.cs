namespace PurposeOriginal.Api.Domain.Files;

/// <summary>Pending = uploaded but not yet part of a submitted application (deleted after 24 hours); Attached = kept.</summary>
public enum FileStatus { Pending, Attached }

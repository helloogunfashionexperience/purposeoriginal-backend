namespace PurposeOriginal.Api.Features.Common;

/// <summary>A generated CSV file for download.</summary>
public sealed record CsvFile(byte[] Content, string FileName, int RowCount);

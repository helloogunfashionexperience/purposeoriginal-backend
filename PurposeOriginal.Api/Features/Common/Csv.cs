using System.Globalization;
using CsvHelper;
using PurposeOriginal.Api.Infrastructure.Common;

namespace PurposeOriginal.Api.Features.Common;

/// <summary>
/// CSV exports for staff: UTF-8 with a byte-order mark (so Excel reads Nigerian names correctly), and cells that start
/// like a formula (=, +, -, @) escaped, so a name typed by the public can't run as a formula in Excel.
/// </summary>
public static class Csv
{
    public static byte[] Write(string[] header, IEnumerable<string?[]> rows)
    {
        using var stream = new MemoryStream();
        var options = new CsvWriterOptions { Injection = CsvInjection.Escape, WriteByteOrderMark = true, FormatProvider = CultureInfo.InvariantCulture };
        using (var csv = CsvWriter.Create(stream, options, leaveOpen: true))
        {
            csv.WriteHeader(header);
            foreach (var row in rows) csv.WriteRecord(row);
        }
        return stream.ToArray();
    }

    public static string Num(int value) => value.ToString(CultureInfo.InvariantCulture);

    /// <summary>Kobo as naira with two decimals, e.g. 2000000 → 20000.00.</summary>
    public static string Naira(long kobo) => (kobo / 100m).ToString("0.00", CultureInfo.InvariantCulture);

    public static string? Lagos(DateTime? utc) =>
        utc is { } value ? LagosTime.ToLagos(value).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : null;
}

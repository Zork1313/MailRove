using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using MailRove.Localization;
using MailRove.Models;

namespace MailRove.Export;

public interface IExportService
{
    Task<ExportResult> ExportAsync(IReadOnlyList<MailRecord> items, string path, ExportOptions options,
        IBodyProvider? bodies, IProgress<int>? progress, CancellationToken cancellationToken);
}

/// <summary>
/// Esportazione in XLSX, CSV, JSON e TXT. Il file viene scritto in un file temporaneo nella stessa cartella e
/// rinominato solo al termine: un'esportazione annullata o fallita non lascia file parziali.
/// </summary>
public sealed class ExportService : IExportService
{
    public static string BodyUnavailablePlaceholder => Localizer.T("Export.BodyUnavailable");

    public async Task<ExportResult> ExportAsync(IReadOnlyList<MailRecord> items, string path, ExportOptions options,
        IBodyProvider? bodies, IProgress<int>? progress, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(options);
        var columns = options.Columns.Distinct().ToList();
        if (columns.Count == 0) throw new ArgumentException(Localizer.T("Export.Error.NoColumns"));
        if (columns.Contains(ExportColumn.Body) && bodies is null)
            throw new ArgumentException("A body provider is required to export the Body column.");

        var directory = Path.GetDirectoryName(Path.GetFullPath(path))!;
        Directory.CreateDirectory(directory);
        var temp = Path.Combine(directory, "." + Path.GetFileName(path) + "." + Guid.NewGuid().ToString("N")[..8] + ".tmp");

        var rows = new RowSource(items, columns.Contains(ExportColumn.Body) ? bodies : null, progress);
        int split = 0;
        try
        {
            switch (options.Format)
            {
                case ExportFormat.Csv:
                    await WriteCsvAsync(temp, rows, columns, options, cancellationToken).ConfigureAwait(false);
                    break;
                case ExportFormat.Json:
                    await WriteJsonAsync(temp, rows, columns, cancellationToken).ConfigureAwait(false);
                    break;
                case ExportFormat.Txt:
                    await WriteTxtAsync(temp, rows, columns, cancellationToken).ConfigureAwait(false);
                    break;
                case ExportFormat.Xlsx:
                    split = await ExcelExporter.WriteAsync(temp, rows, columns, options, cancellationToken).ConfigureAwait(false);
                    break;
                default:
                    throw new NotSupportedException(options.Format.ToString());
            }
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temp, path, overwrite: true);
        }
        finally
        {
            try { if (File.Exists(temp)) File.Delete(temp); } catch { /* ignorato */ }
        }

        return new ExportResult { Exported = rows.Count, BodyErrors = rows.BodyErrors, CellsSplit = split, Path = path };
    }

    // ---------- CSV ----------

    private static async Task WriteCsvAsync(string path, RowSource rows, List<ExportColumn> columns, ExportOptions options, CancellationToken ct)
    {
        var sep = options.Csv.Separator;
        if (sep is '"' or '\r' or '\n') throw new ArgumentException(Localizer.T("Export.Error.InvalidSeparator"));
        var encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: options.Csv.IncludeBom);
        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
        await using var writer = new StreamWriter(stream, encoding, 1 << 16);
        writer.NewLine = "\r\n";

        await writer.WriteLineAsync(string.Join(sep, columns.Select(c => CsvEscape(ExportColumns.Header(c), sep)))).ConfigureAwait(false);
        await foreach (var (record, body) in rows.ReadAsync(ct).ConfigureAwait(false))
        {
            var line = new StringBuilder();
            for (int i = 0; i < columns.Count; i++)
            {
                if (i > 0) line.Append(sep);
                var value = ExportColumns.TextValue(record, columns[i], body);
                if (options.ProtectAgainstFormulaInjection && columns[i] != ExportColumn.ReceivedTime)
                    value = FormulaGuard.NeutralizeForCsv(value);
                line.Append(CsvEscape(value, sep));
            }
            await writer.WriteLineAsync(line.ToString()).ConfigureAwait(false);
        }
        await writer.FlushAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Escape RFC 4180: il campo viene racchiuso tra virgolette se contiene separatore, virgolette o ritorni a capo.</summary>
    public static string CsvEscape(string? value, char separator)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        bool quote = value.IndexOfAny(new[] { separator, '"', '\r', '\n' }) >= 0
                     || value[0] == ' ' || value[^1] == ' ';
        return quote ? "\"" + value.Replace("\"", "\"\"") + "\"" : value;
    }

    // ---------- JSON ----------

    private static async Task WriteJsonAsync(string path, RowSource rows, List<ExportColumn> columns, CancellationToken ct)
    {
        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
        await using var json = new Utf8JsonWriter(stream, new JsonWriterOptions
        {
            Indented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
        });
        json.WriteStartObject();
        json.WriteString("exportedAt", DateTimeOffset.Now);
        json.WriteNumber("count", rows.Total);
        json.WriteStartArray("items");
        int n = 0;
        await foreach (var (record, body) in rows.ReadAsync(ct).ConfigureAwait(false))
        {
            json.WriteStartObject();
            foreach (var c in columns)
            {
                if (c == ExportColumn.ReceivedTime)
                    json.WriteString(ExportColumns.JsonName(c), new DateTimeOffset(record.ReceivedTime));
                else
                    json.WriteString(ExportColumns.JsonName(c), ExportColumns.TextValue(record, c, body));
            }
            json.WriteEndObject();
            if (++n % 200 == 0) await json.FlushAsync(ct).ConfigureAwait(false);
        }
        json.WriteEndArray();
        json.WriteEndObject();
        await json.FlushAsync(ct).ConfigureAwait(false);
    }

    // ---------- TXT ----------

    private static async Task WriteTxtAsync(string path, RowSource rows, List<ExportColumn> columns, CancellationToken ct)
    {
        await using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
        await using var writer = new StreamWriter(stream, new UTF8Encoding(true), 1 << 16);
        writer.NewLine = "\r\n";
        int n = 0;
        var labelWidth = columns.Where(c => c != ExportColumn.Body).Select(c => ExportColumns.Header(c).Length).DefaultIfEmpty(0).Max();
        await foreach (var (record, body) in rows.ReadAsync(ct).ConfigureAwait(false))
        {
            n++;
            await writer.WriteLineAsync(Localizer.T("Export.Txt.Header", n, rows.Total)).ConfigureAwait(false);
            foreach (var c in columns.Where(c => c != ExportColumn.Body))
                await writer.WriteLineAsync($"{ExportColumns.Header(c).PadRight(labelWidth)} : {ExportColumns.TextValue(record, c, body)}").ConfigureAwait(false);
            if (columns.Contains(ExportColumn.Body))
            {
                await writer.WriteLineAsync(Localizer.T("Export.Txt.BodyLabel")).ConfigureAwait(false);
                await writer.WriteLineAsync(body ?? string.Empty).ConfigureAwait(false);
            }
            await writer.WriteLineAsync().ConfigureAwait(false);
        }
        await writer.FlushAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Scorre i record leggendo il corpo solo se richiesto, con avanzamento e conteggio errori.</summary>
    internal sealed class RowSource
    {
        private readonly IReadOnlyList<MailRecord> _items;
        private readonly IBodyProvider? _bodies;
        private readonly IProgress<int>? _progress;

        public RowSource(IReadOnlyList<MailRecord> items, IBodyProvider? bodies, IProgress<int>? progress)
        {
            _items = items;
            _bodies = bodies;
            _progress = progress;
        }

        public int Total => _items.Count;
        public int Count { get; private set; }
        public int BodyErrors { get; private set; }

        public async IAsyncEnumerable<(MailRecord Record, string? Body)> ReadAsync(
            [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
        {
            Count = 0;
            BodyErrors = 0;
            foreach (var item in _items)
            {
                ct.ThrowIfCancellationRequested();
                string? body = null;
                if (_bodies is not null)
                {
                    try
                    {
                        body = await _bodies.GetBodyAsync(item, ct).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        throw;
                    }
                    catch
                    {
                        BodyErrors++;
                        body = BodyUnavailablePlaceholder;
                    }
                }
                Count++;
                if (Count % 25 == 0 || Count == _items.Count) _progress?.Report(Count);
                yield return (item, body);
            }
        }
    }
}

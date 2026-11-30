using MailRove.Models;

namespace MailRove.Export;

public enum ExportFormat { Xlsx, Csv, Json, Txt }

public enum ExportColumn { ReceivedTime, SenderDomain, SenderAddress, SenderName, Subject, Body, Folder }

public enum ExportScope { All, Selected }

public sealed class CsvOptions
{
    public char Separator { get; set; } = ';';
    public bool IncludeBom { get; set; } = true;
}

public sealed class ExportOptions
{
    public ExportFormat Format { get; set; } = ExportFormat.Xlsx;
    public List<ExportColumn> Columns { get; set; } = ExportColumns.All.ToList();
    public CsvOptions Csv { get; set; } = new();
    /// <summary>Neutralizza i valori che Excel interpreterebbe come formule (=, +, -, @, tab, CR).</summary>
    public bool ProtectAgainstFormulaInjection { get; set; } = true;
}

public static class ExportColumns
{
    public static IReadOnlyList<ExportColumn> All { get; } = Enum.GetValues<ExportColumn>();

    public static string Header(ExportColumn c) => Localization.Localizer.T("Export.Column." + c);

    public static string JsonName(ExportColumn c) => c switch
    {
        ExportColumn.ReceivedTime => "receivedTime",
        ExportColumn.SenderDomain => "senderDomain",
        ExportColumn.SenderAddress => "senderAddress",
        ExportColumn.SenderName => "senderName",
        ExportColumn.Subject => "subject",
        ExportColumn.Body => "body",
        ExportColumn.Folder => "folder",
        _ => c.ToString()
    };

    public static string TextValue(MailRecord r, ExportColumn c, string? body) => c switch
    {
        ExportColumn.ReceivedTime => r.ReceivedTime.ToString("yyyy-MM-dd HH:mm:ss"),
        ExportColumn.SenderDomain => r.SenderDomain,
        ExportColumn.SenderAddress => r.SenderAddress,
        ExportColumn.SenderName => r.SenderName,
        ExportColumn.Subject => r.Subject,
        ExportColumn.Body => body ?? string.Empty,
        ExportColumn.Folder => r.FolderPath,
        _ => string.Empty
    };
}

/// <summary>Fornisce il corpo completo dei messaggi durante l'esportazione (letto da Outlook su richiesta).</summary>
public interface IBodyProvider
{
    Task<string> GetBodyAsync(MailRecord record, CancellationToken cancellationToken);
}

public sealed class ExportResult
{
    public int Exported { get; init; }
    public int BodyErrors { get; init; }
    public int CellsSplit { get; init; }
    public required string Path { get; init; }
}

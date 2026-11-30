using ClosedXML.Excel;
using MailRove.Infrastructure;
using MailRove.Localization;

namespace MailRove.Export;

/// <summary>
/// Esportazione XLSX con ClosedXML.
/// Limite di 32.767 caratteri per cella: i testi più lunghi vengono troncati nella cella con un'indicazione esplicita
/// e il testo completo viene riportato, suddiviso in parti, nel foglio "Testo esteso" (nessuna perdita di dati).
/// </summary>
internal static class ExcelExporter
{
    public const int MaxCellLength = 32767;
    public static string OverflowSheetName => Localizer.T("Export.Excel.OverflowSheet");
    public static string MainSheetName => Localizer.T("Export.Excel.MainSheet");
    public static string SummarySheetName => Localizer.T("Export.Excel.SummarySheet");
    private const int OverflowChunk = 32000;

    public static async Task<int> WriteAsync(string path, ExportService.RowSource rows, List<ExportColumn> columns,
        ExportOptions options, CancellationToken ct)
    {
        using var wb = new XLWorkbook();
        var ws = wb.Worksheets.Add(MainSheetName);
        IXLWorksheet? overflow = null;
        int overflowRow = 1;
        int splitCells = 0;
        var domainCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        for (int c = 0; c < columns.Count; c++)
            ws.Cell(1, c + 1).Value = ExportColumns.Header(columns[c]);

        int row = 1;
        await foreach (var (record, body) in rows.ReadAsync(ct).ConfigureAwait(false))
        {
            row++;
            var domainKey = string.IsNullOrEmpty(record.SenderDomain) ? Localizer.T("Common.UnresolvedDomain") : record.SenderDomain;
            domainCounts[domainKey] = domainCounts.TryGetValue(domainKey, out var n) ? n + 1 : 1;

            for (int c = 0; c < columns.Count; c++)
            {
                var cell = ws.Cell(row, c + 1);
                var column = columns[c];
                if (column == ExportColumn.ReceivedTime)
                {
                    cell.Value = record.ReceivedTime;
                    continue;
                }

                var text = TextUtils.RemoveInvalidXmlChars(ExportColumns.TextValue(record, column, body));
                if (text.Length > MaxCellLength)
                {
                    splitCells++;
                    if (overflow is null)
                    {
                        overflow = wb.Worksheets.Add(OverflowSheetName);
                        overflow.Cell(1, 1).Value = Localizer.T("Export.Excel.Overflow.Row", MainSheetName);
                        overflow.Cell(1, 2).Value = Localizer.T("Export.Excel.Overflow.Column");
                        overflow.Cell(1, 3).Value = Localizer.T("Export.Excel.Overflow.Part");
                        overflow.Cell(1, 4).Value = Localizer.T("Export.Excel.Overflow.Text");
                    }
                    var parts = TextUtils.Chunk(text, OverflowChunk).ToList();
                    for (int p = 0; p < parts.Count; p++)
                    {
                        overflowRow++;
                        overflow.Cell(overflowRow, 1).Value = row;
                        overflow.Cell(overflowRow, 2).Value = ExportColumns.Header(column);
                        overflow.Cell(overflowRow, 3).Value = $"{p + 1}/{parts.Count}";
                        SetText(overflow.Cell(overflowRow, 4), parts[p], options.ProtectAgainstFormulaInjection);
                    }
                    var marker = "\n" + Localizer.T("Export.Excel.TruncatedMarker", text.Length, OverflowSheetName, row, parts.Count);
                    var keep = MaxCellLength - marker.Length;
                    if (char.IsHighSurrogate(text[keep - 1])) keep--;
                    text = text[..keep] + marker;
                }
                SetText(cell, text, options.ProtectAgainstFormulaInjection);
            }
        }

        FormatMainSheet(ws, columns, row);
        if (overflow is not null)
        {
            StyleHeader(overflow.Range(1, 1, 1, 4));
            overflow.SheetView.FreezeRows(1);
            overflow.Column(1).Width = 18;
            overflow.Column(2).Width = 16;
            overflow.Column(3).Width = 8;
            overflow.Column(4).Width = 120;
            overflow.Column(4).Style.Alignment.WrapText = true;
            overflow.Columns(1, 3).Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
            if (overflowRow > 1) overflow.Range(1, 1, overflowRow, 4).SetAutoFilter();
        }
        WriteSummary(wb, domainCounts, row - 1, splitCells);

        ct.ThrowIfCancellationRequested();
        await using (var fs = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            wb.SaveAs(fs);
        }
        return splitCells;
    }

    private static void SetText(IXLCell cell, string text, bool protect)
    {
        // Il valore viene sempre scritto come testo (mai come formula). Per i valori che inizierebbero una formula
        // si imposta inoltre il "prefisso apice" (come digitare ' in Excel), così anche una nuova modifica
        // della cella da parte dell'utente non trasforma il contenuto in formula.
        cell.SetValue(text);
        if (protect && FormulaGuard.IsDangerous(text))
            cell.Style.IncludeQuotePrefix = true;
    }

    private static void StyleHeader(IXLRange header)
    {
        header.Style.Font.Bold = true;
        header.Style.Font.FontColor = XLColor.White;
        header.Style.Fill.BackgroundColor = XLColor.FromHtml("#1F4E79");
        header.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
    }

    private static void FormatMainSheet(IXLWorksheet ws, List<ExportColumn> columns, int lastRow)
    {
        StyleHeader(ws.Range(1, 1, 1, columns.Count));
        ws.Row(1).Height = 22;
        ws.SheetView.FreezeRows(1);
        ws.Range(1, 1, Math.Max(1, lastRow), columns.Count).SetAutoFilter();

        for (int c = 0; c < columns.Count; c++)
        {
            var col = ws.Column(c + 1);
            col.Style.Alignment.Vertical = XLAlignmentVerticalValues.Top;
            switch (columns[c])
            {
                case ExportColumn.ReceivedTime:
                    col.Width = 18;
                    col.Style.DateFormat.Format = "dd/mm/yyyy hh:mm";
                    break;
                case ExportColumn.SenderDomain: col.Width = 24; break;
                case ExportColumn.SenderAddress: col.Width = 34; break;
                case ExportColumn.SenderName: col.Width = 28; break;
                case ExportColumn.Subject: col.Width = 55; break;
                case ExportColumn.Folder: col.Width = 36; break;
                case ExportColumn.Body:
                    col.Width = 90;
                    col.Style.Alignment.WrapText = true;
                    break;
            }
        }
    }

    private static void WriteSummary(XLWorkbook wb, Dictionary<string, int> counts, int total, int splitCells)
    {
        var ws = wb.Worksheets.Add(SummarySheetName);
        ws.Cell(1, 1).Value = Localizer.T("Export.Column.SenderDomain");
        ws.Cell(1, 2).Value = Localizer.T("Export.Excel.Summary.Count");
        int r = 1;
        foreach (var kv in counts.OrderByDescending(k => k.Value).ThenBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
        {
            r++;
            ws.Cell(r, 1).SetValue(kv.Key);
            ws.Cell(r, 2).Value = kv.Value;
        }
        r++;
        ws.Cell(r, 1).Value = Localizer.T("Export.Excel.Summary.Total");
        ws.Cell(r, 2).Value = total;
        ws.Range(r, 1, r, 2).Style.Font.Bold = true;
        ws.Range(r, 1, r, 2).Style.Border.TopBorder = XLBorderStyleValues.Thin;

        StyleHeader(ws.Range(1, 1, 1, 2));
        ws.SheetView.FreezeRows(1);
        ws.Column(1).Width = 40;
        ws.Column(2).Width = 12;

        ws.Cell(1, 4).Value = Localizer.T("Export.Excel.Summary.ExportedAt");
        ws.Cell(1, 5).Value = DateTime.Now;
        ws.Cell(1, 5).Style.DateFormat.Format = "dd/mm/yyyy hh:mm";
        ws.Cell(2, 4).Value = Localizer.T("Export.Excel.Summary.LongCells");
        ws.Cell(2, 5).Value = splitCells;
        ws.Column(4).Width = 30;
        ws.Column(5).Width = 18;
        ws.Range(1, 4, 2, 4).Style.Font.Bold = true;
    }
}

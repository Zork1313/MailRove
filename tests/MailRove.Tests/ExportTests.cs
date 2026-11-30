using System.Text;
using System.Text.Json;
using ClosedXML.Excel;
using MailRove.Export;
using MailRove.Models;

namespace MailRove.Tests;

internal sealed class FakeBodies : IBodyProvider
{
    public Dictionary<string, string> Bodies { get; } = new();
    public HashSet<string> Failing { get; } = new();

    public Task<string> GetBodyAsync(MailRecord record, CancellationToken ct)
    {
        if (Failing.Contains(record.EntryId)) throw new InvalidOperationException("non leggibile");
        return Task.FromResult(Bodies.GetValueOrDefault(record.EntryId, "Corpo " + record.EntryId));
    }
}

public sealed class ExportTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "eme-tests-" + Guid.NewGuid().ToString("N"));

    public ExportTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }

    private static MailRecord Rec(string id, string subject = "Oggetto", string domain = "example.com", string name = "Mario Rossi") => new()
    {
        EntryId = id,
        StoreId = "S",
        ReceivedTime = new DateTime(2026, 11, 30, 10, 15, 0),
        SenderAddress = "mario@" + domain,
        SenderDomain = domain,
        SenderName = name,
        Subject = subject,
        FolderPath = @"\\Box\Inbox"
    };

    private Task<ExportResult> Export(ExportFormat format, IReadOnlyList<MailRecord> items, FakeBodies? bodies = null,
        Action<ExportOptions>? configure = null, string? name = null, CancellationToken ct = default)
    {
        var options = new ExportOptions { Format = format };
        configure?.Invoke(options);
        var path = Path.Combine(_dir, name ?? "out." + format.ToString().ToLowerInvariant());
        return new ExportService().ExportAsync(items, path, options, bodies ?? new FakeBodies(), null, ct);
    }

    // ---------------- CSV ----------------

    [Fact]
    public async Task Csv_has_bom_header_and_crlf()
    {
        var result = await Export(ExportFormat.Csv, new[] { Rec("1") });
        var bytes = await File.ReadAllBytesAsync(result.Path);
        Assert.Equal(new byte[] { 0xEF, 0xBB, 0xBF }, bytes[..3]);
        var text = Encoding.UTF8.GetString(bytes[3..]);
        Assert.StartsWith("Data ricezione;Dominio mittente;Indirizzo mittente;Nome mittente;Oggetto;Corpo;Cartella\r\n", text);
        Assert.Contains("2026-11-30 10:15:00;example.com;mario@example.com;Mario Rossi;Oggetto;Corpo 1;\\\\Box\\Inbox\r\n", text);
    }

    [Fact]
    public async Task Csv_without_bom_and_custom_separator()
    {
        var result = await Export(ExportFormat.Csv, new[] { Rec("1", "a,b") }, configure: o =>
        {
            o.Csv.IncludeBom = false;
            o.Csv.Separator = ',';
            o.Columns = new() { ExportColumn.Subject, ExportColumn.SenderDomain };
        });
        var bytes = await File.ReadAllBytesAsync(result.Path);
        Assert.NotEqual(0xEF, bytes[0]);
        Assert.Equal("Oggetto,Dominio mittente\r\n\"a,b\",example.com\r\n", Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public async Task Csv_escapes_quotes_and_preserves_newlines()
    {
        var bodies = new FakeBodies();
        bodies.Bodies["1"] = "Riga 1\r\nRiga \"2\";\nRiga 3";
        var result = await Export(ExportFormat.Csv, new[] { Rec("1", "Oggetto \"citato\"") }, bodies,
            o => o.Columns = new() { ExportColumn.Subject, ExportColumn.Body });
        var text = await File.ReadAllTextAsync(result.Path);
        Assert.Contains("\"Oggetto \"\"citato\"\"\";\"Riga 1\r\nRiga \"\"2\"\";\nRiga 3\"\r\n", text);
    }

    [Theory]
    [InlineData("a;b", ';', "\"a;b\"")]
    [InlineData("a\tb", '\t', "\"a\tb\"")]
    [InlineData(" spazio", ';', "\" spazio\"")]
    [InlineData("semplice", ';', "semplice")]
    [InlineData("", ';', "")]
    public void CsvEscape_cases(string value, char sep, string expected) =>
        Assert.Equal(expected, ExportService.CsvEscape(value, sep));

    // ---------------- Formula injection ----------------

    [Theory]
    [InlineData("=1+1", true)]
    [InlineData("+39 333", true)]
    [InlineData("-2", true)]
    [InlineData("@SUM(A1)", true)]
    [InlineData("\t=cmd", true)]
    [InlineData("   =HYPERLINK(\"http://x\")", true)]
    [InlineData("＝1+1", true)]
    [InlineData("Richiesta RAS", false)]
    [InlineData("", false)]
    public void FormulaGuard_detects_dangerous_values(string value, bool dangerous) =>
        Assert.Equal(dangerous, FormulaGuard.IsDangerous(value));

    [Fact]
    public async Task Csv_neutralizes_formulas_from_email_content()
    {
        var bodies = new FakeBodies();
        bodies.Bodies["1"] = "@SUM(1+1)*cmd|' /C calc'!A0";
        var result = await Export(ExportFormat.Csv, new[] { Rec("1", "=HYPERLINK(\"http://attacker.test\",\"clic\")", name: "-Malevolo") }, bodies,
            o => o.Columns = new() { ExportColumn.Subject, ExportColumn.SenderName, ExportColumn.Body });
        var lines = (await File.ReadAllTextAsync(result.Path)).Split("\r\n");
        Assert.Equal("\"'=HYPERLINK(\"\"http://attacker.test\"\",\"\"clic\"\")\";'-Malevolo;'@SUM(1+1)*cmd|' /C calc'!A0", lines[1]);
    }

    [Fact]
    public async Task Csv_formula_protection_can_be_disabled()
    {
        var result = await Export(ExportFormat.Csv, new[] { Rec("1", "=1+1") }, configure: o =>
        {
            o.ProtectAgainstFormulaInjection = false;
            o.Columns = new() { ExportColumn.Subject };
        });
        Assert.Equal("=1+1", (await File.ReadAllTextAsync(result.Path)).Split("\r\n")[1]);
    }

    [Fact]
    public async Task Excel_never_writes_formulas_and_marks_dangerous_cells_as_text()
    {
        var result = await Export(ExportFormat.Xlsx, new[] { Rec("1", "=cmd|' /C calc'!A0"), Rec("2", "Normale") },
            configure: o => o.Columns = new() { ExportColumn.Subject });
        using var wb = new XLWorkbook(result.Path);
        var ws = wb.Worksheet(ExcelExporter.MainSheetName);
        var dangerous = ws.Cell(2, 1);
        Assert.False(dangerous.HasFormula);
        Assert.Equal(XLDataType.Text, dangerous.DataType);
        Assert.Equal("=cmd|' /C calc'!A0", dangerous.GetString());
        Assert.True(dangerous.Style.IncludeQuotePrefix);
        Assert.False(ws.Cell(3, 1).Style.IncludeQuotePrefix);
    }

    // ---------------- Excel ----------------

    [Fact]
    public async Task Excel_has_formatted_header_filter_freeze_and_summary()
    {
        var items = new[] { Rec("1"), Rec("2", domain: "alpha.example"), Rec("3"), Rec("4", domain: "") };
        var result = await Export(ExportFormat.Xlsx, items);
        Assert.Equal(4, result.Exported);

        using var wb = new XLWorkbook(result.Path);
        var ws = wb.Worksheet(ExcelExporter.MainSheetName);
        Assert.Equal("Data ricezione", ws.Cell(1, 1).GetString());
        Assert.Equal("Cartella", ws.Cell(1, 7).GetString());
        Assert.True(ws.Cell(1, 1).Style.Font.Bold);
        Assert.True(ws.AutoFilter.IsEnabled);
        Assert.Equal(1, ws.SheetView.SplitRow);
        Assert.Equal(new DateTime(2026, 11, 30, 10, 15, 0), ws.Cell(2, 1).GetDateTime());
        Assert.True(ws.Column(6).Style.Alignment.WrapText);
        Assert.InRange(ws.Column(5).Width, 30, 120);

        var summary = wb.Worksheet(ExcelExporter.SummarySheetName);
        Assert.Equal("example.com", summary.Cell(2, 1).GetString());
        Assert.Equal(2, summary.Cell(2, 2).GetValue<int>());
        Assert.Equal("Totale", summary.Cell(5, 1).GetString());
        Assert.Equal(4, summary.Cell(5, 2).GetValue<int>());
        Assert.Contains(Enumerable.Range(2, 3), r => summary.Cell(r, 1).GetString() == "(non risolto)");
    }

    [Fact]
    public async Task Excel_long_body_is_split_without_data_loss()
    {
        var body = string.Concat(Enumerable.Range(0, 9000).Select(i => $"r{i:D5}|")) + "FINE"; // ~63,000 characters
        var bodies = new FakeBodies();
        bodies.Bodies["1"] = body;
        var result = await Export(ExportFormat.Xlsx, new[] { Rec("1") }, bodies, o => o.Columns = new() { ExportColumn.Subject, ExportColumn.Body });
        Assert.Equal(1, result.CellsSplit);

        using var wb = new XLWorkbook(result.Path);
        var cell = wb.Worksheet(ExcelExporter.MainSheetName).Cell(2, 2).GetString();
        Assert.True(cell.Length <= ExcelExporter.MaxCellLength);
        Assert.Contains("TESTO TRONCATO", cell);
        Assert.StartsWith(body[..1000], cell);

        var overflow = wb.Worksheet(ExcelExporter.OverflowSheetName);
        var parts = overflow.RowsUsed().Skip(1).Select(r => r.Cell(4).GetString()).ToList();
        Assert.Equal(2, parts.Count);
        Assert.Equal(body, string.Concat(parts));
        Assert.Equal(2, overflow.Cell(2, 1).GetValue<int>()); // reference to the row in the Email sheet
    }

    [Fact]
    public async Task Excel_removes_xml_invalid_characters()
    {
        var result = await Export(ExportFormat.Xlsx, new[] { Rec("1", "Ciao\u0001\u0008 mondo\uD800") }, configure: o => o.Columns = new() { ExportColumn.Subject });
        using var wb = new XLWorkbook(result.Path);
        Assert.Equal("Ciao mondo", wb.Worksheet(1).Cell(2, 1).GetString());
    }

    // ---------------- JSON / TXT ----------------

    [Fact]
    public async Task Json_is_valid_and_contains_selected_columns()
    {
        var result = await Export(ExportFormat.Json, new[] { Rec("1", "Accentate àèé \"quote\"") }, configure: o => o.Columns = new() { ExportColumn.ReceivedTime, ExportColumn.Subject, ExportColumn.Body });
        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(result.Path));
        Assert.Equal(1, doc.RootElement.GetProperty("count").GetInt32());
        var item = doc.RootElement.GetProperty("items")[0];
        Assert.Equal("Accentate àèé \"quote\"", item.GetProperty("subject").GetString());
        Assert.Equal("Corpo 1", item.GetProperty("body").GetString());
        Assert.Equal(new DateTime(2026, 11, 30, 10, 15, 0), item.GetProperty("receivedTime").GetDateTimeOffset().DateTime);
        Assert.False(item.TryGetProperty("folder", out _));
    }

    [Fact]
    public async Task Txt_contains_labelled_fields_and_body()
    {
        var result = await Export(ExportFormat.Txt, new[] { Rec("1"), Rec("2") });
        var text = await File.ReadAllTextAsync(result.Path);
        Assert.Contains("===== Email 1 di 2 =====", text);
        Assert.Contains("Oggetto", text);
        Assert.Contains("Corpo:\r\nCorpo 2", text);
    }

    // ---------------- Robustness ----------------

    [Fact]
    public async Task Unreadable_bodies_are_marked_explicitly()
    {
        var bodies = new FakeBodies();
        bodies.Failing.Add("2");
        var result = await Export(ExportFormat.Csv, new[] { Rec("1"), Rec("2") }, bodies, o => o.Columns = new() { ExportColumn.Body });
        Assert.Equal(1, result.BodyErrors);
        Assert.Contains(ExportService.BodyUnavailablePlaceholder, await File.ReadAllTextAsync(result.Path));
    }

    [Fact]
    public async Task Body_is_not_read_when_column_not_selected()
    {
        var bodies = new FakeBodies();
        bodies.Failing.Add("1");
        var result = await Export(ExportFormat.Csv, new[] { Rec("1") }, bodies, o => o.Columns = new() { ExportColumn.Subject });
        Assert.Equal(0, result.BodyErrors);
    }

    [Fact]
    public async Task Cancelled_export_leaves_no_file()
    {
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Export(ExportFormat.Xlsx, new[] { Rec("1") }, name: "annullato.xlsx", ct: cts.Token));
        Assert.Empty(Directory.GetFiles(_dir));
    }

    [Fact]
    public async Task No_columns_is_rejected() =>
        await Assert.ThrowsAsync<ArgumentException>(() => Export(ExportFormat.Csv, new[] { Rec("1") }, configure: o => o.Columns = new()));
}

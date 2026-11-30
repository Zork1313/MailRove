using MailRove.Export;
using MailRove.Filtering;

namespace MailRove.Configuration;

public enum AppTheme { Dark, Light, System }

/// <summary>UI preferences and the last configuration used. No email content is ever stored.</summary>
public sealed class AppSettings
{
    public int SchemaVersion { get; set; } = 1;
    public AppTheme Theme { get; set; } = AppTheme.Dark;

    /// <summary>UI language: "auto" (Windows language) or en, it, fr, de, es.</summary>
    public string Language { get; set; } = "auto";

    public WindowPlacement Window { get; set; } = new();
    public double SidebarWidth { get; set; } = 200;
    public bool SidebarCollapsed { get; set; }
    public bool FiltersExpanded { get; set; } = true;
    public bool PreviewVisible { get; set; } = true;
    public double PreviewWidth { get; set; } = 420;

    public SearchCriteria? LastCriteria { get; set; }
    public string? LastMailboxId { get; set; }
    public List<string> SharedMailboxes { get; set; } = new();

    public ExportSettings Export { get; set; } = new();
}

public sealed class WindowPlacement
{
    public double Left { get; set; } = double.NaN;
    public double Top { get; set; } = double.NaN;
    public double Width { get; set; } = 1400;
    public double Height { get; set; } = 860;
    public bool Maximized { get; set; }
}

public sealed class ExportSettings
{
    public ExportFormat Format { get; set; } = ExportFormat.Xlsx;
    public ExportScope Scope { get; set; } = ExportScope.All;
    public List<ExportColumn> Columns { get; set; } = ExportColumns.All.ToList();
    public char CsvSeparator { get; set; } = ';';
    public bool CsvIncludeBom { get; set; } = true;
    public bool ProtectAgainstFormulaInjection { get; set; } = true;
    public string? LastDirectory { get; set; }
}

/// <summary>Saved filter.</summary>
public sealed class SearchPreset
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Name { get; set; } = string.Empty;
    public SearchCriteria Criteria { get; set; } = new();
    public DateTime CreatedAt { get; set; } = DateTime.Now;
    public DateTime ModifiedAt { get; set; } = DateTime.Now;
}

/// <summary>File format used to import/export presets.</summary>
public sealed class PresetFile
{
    public string Format { get; set; } = "MailRove.Presets";
    public int Version { get; set; } = 1;
    public List<SearchPreset> Presets { get; set; } = new();
}

using System.ComponentModel;

namespace MailRove.Models;

/// <summary>
/// Email found by a search. It holds only metadata and a body preview:
/// the full body is read on demand (preview/export) and is never written to disk.
/// </summary>
public sealed class MailRecord : INotifyPropertyChanged
{
    private string _bodyPreview = string.Empty;

    public required string EntryId { get; init; }
    public required string StoreId { get; init; }
    public DateTime ReceivedTime { get; init; }
    public string SenderName { get; init; } = string.Empty;
    public string SenderAddress { get; init; } = string.Empty;
    public string SenderDomain { get; init; } = string.Empty;
    public string Subject { get; init; } = string.Empty;
    public string FolderPath { get; init; } = string.Empty;
    public string? InternetMessageId { get; init; }

    public string BodyPreview
    {
        get => _bodyPreview;
        set
        {
            if (_bodyPreview == value) return;
            _bodyPreview = value ?? string.Empty;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(BodyPreview)));
        }
    }

    /// <summary>Unique key (store + EntryID) used to prevent duplicates.</summary>
    public string Key => StoreId + "|" + EntryId;

    public event PropertyChangedEventHandler? PropertyChanged;
}

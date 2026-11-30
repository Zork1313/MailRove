using System.ComponentModel;

namespace MailRove.Models;

/// <summary>
/// Email trovata dalla ricerca. Contiene solo metadati e un'anteprima del corpo:
/// il corpo completo viene letto su richiesta (anteprima/esportazione) e non viene mai salvato su disco.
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

    /// <summary>Chiave univoca (store + EntryID) usata per prevenire duplicati.</summary>
    public string Key => StoreId + "|" + EntryId;

    public event PropertyChangedEventHandler? PropertyChanged;
}

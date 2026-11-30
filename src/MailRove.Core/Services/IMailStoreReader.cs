using MailRove.Models;

namespace MailRove.Services;

/// <summary>Raw message metadata, read without opening the item (e.g. through an Outlook Table).</summary>
public sealed class RawMailRow
{
    public required string EntryId { get; init; }
    public required string StoreId { get; init; }
    public DateTime ReceivedTime { get; init; }
    public string? Subject { get; init; }
    public string? SenderName { get; init; }
    public string? SenderEmailAddress { get; init; }
    public string? SenderAddressType { get; init; }
    public string? SenderSmtpAddress { get; init; }
    public string? SentRepresentingSmtpAddress { get; init; }
    public string? MessageClass { get; init; }
    public string? InternetMessageId { get; init; }
    /// <summary>First lines of the body, if available without opening the item.</summary>
    public string? BodyPreview { get; init; }
    public string FolderPath { get; init; } = string.Empty;
}

/// <summary>
/// Message source. The Outlook implementation is only ever called on the owning STA thread.
/// </summary>
public interface IMailStoreReader
{
    /// <summary>
    /// Enumerates the messages in a folder. The range is a hint for prefiltering
    /// (the exact filter is always applied again). Errors on individual items must be reported
    /// through <paramref name="onRowError"/> without stopping the enumeration.
    /// </summary>
    IEnumerable<RawMailRow> ReadRows(FolderScanTarget folder, DateTime? start, DateTime? endExclusive,
        Action<Exception> onRowError, CancellationToken cancellationToken);

    /// <summary>Reads the body as plain text.</summary>
    string? ReadBody(RawMailRow row);

    /// <summary>Resolves the sender's SMTP address when it is missing from the metadata (e.g. internal Exchange senders).</summary>
    string? ResolveSenderSmtp(RawMailRow row);
}

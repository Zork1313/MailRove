namespace MailRove.Outlook;

/// <summary>Costanti del modello a oggetti di Outlook (late binding, nessun PIA).</summary>
internal static class OutlookConstants
{
    // OlDefaultFolders
    public const int olFolderDeletedItems = 3;
    public const int olFolderOutbox = 4;
    public const int olFolderSentMail = 5;
    public const int olFolderInbox = 6;
    public const int olFolderDrafts = 16;
    public const int olFolderConflicts = 19;
    public const int olFolderSyncIssues = 20;
    public const int olFolderLocalFailures = 21;
    public const int olFolderServerFailures = 22;
    public const int olFolderJunk = 23;

    // OlItemType
    public const int olMailItem = 0;

    // OlObjectClass
    public const int olMail = 43;

    // OlTableContents
    public const int olUserItems = 0;

    // OlExchangeStoreType
    public const int olPrimaryExchangeMailbox = 0;
    public const int olExchangeMailbox = 1;
    public const int olExchangePublicFolder = 2;
    public const int olNotExchange = 3;
    public const int olAdditionalExchangeMailbox = 4;

    // OlAddressEntryUserType
    public const int olExchangeUserAddressEntry = 0;
    public const int olExchangeDistributionListAddressEntry = 1;
    public const int olExchangeRemoteUserAddressEntry = 5;
    public const int olOutlookContactAddressEntry = 10;
    public const int olSmtpAddressEntry = 30;

    // Proprietà MAPI (stringhe Unicode)
    private const string PropTag = "http://schemas.microsoft.com/mapi/proptag/";
    public const string PR_SENDER_NAME = PropTag + "0x0C1A001F";
    public const string PR_SENDER_ADDRTYPE = PropTag + "0x0C1E001F";
    public const string PR_SENDER_EMAIL_ADDRESS = PropTag + "0x0C1F001F";
    public const string PR_SENDER_SMTP_ADDRESS = PropTag + "0x5D01001F";
    public const string PR_SENT_REPRESENTING_SMTP_ADDRESS = PropTag + "0x5D02001F";
    public const string PR_INTERNET_MESSAGE_ID = PropTag + "0x1035001F";
    public const string PR_BODY = PropTag + "0x1000001F";
    public const string PR_SMTP_ADDRESS = PropTag + "0x39FE001F";
    public const string PR_MESSAGE_DELIVERY_TIME = PropTag + "0x0E060040";
    public const string PR_MESSAGE_CLASS = PropTag + "0x001A001F";
}

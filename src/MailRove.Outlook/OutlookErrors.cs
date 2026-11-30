using System.Runtime.InteropServices;
using MailRove.Services;

namespace MailRove.Outlook;

/// <summary>Traduce gli errori COM di Outlook in messaggi comprensibili.</summary>
public static class OutlookErrors
{
    public const int CO_E_SERVER_EXEC_FAILURE = unchecked((int)0x80080005);
    public const int REGDB_E_CLASSNOTREG = unchecked((int)0x80040154);
    public const int CO_E_CLASSSTRING = unchecked((int)0x800401F3);
    public const int MK_E_UNAVAILABLE = unchecked((int)0x800401E3);
    public const int E_ACCESSDENIED = unchecked((int)0x80070005);
    public const int E_ABORT = unchecked((int)0x80004004);
    public const int RPC_E_CALL_REJECTED = unchecked((int)0x80010001);
    public const int RPC_E_SERVERCALL_RETRYLATER = unchecked((int)0x8001010A);
    public const int RPC_S_SERVER_UNAVAILABLE = unchecked((int)0x800706BA);
    public const int RPC_E_DISCONNECTED = unchecked((int)0x80010108);
    public const int MAPI_E_NETWORK_ERROR = unchecked((int)0x80040115);
    public const int MAPI_E_NOT_FOUND = unchecked((int)0x8004010F);

    public static string Describe(Exception ex)
    {
        if (ex is OutlookUnavailableException) return ex.Message;
        int hr = ex.HResult;
        return hr switch
        {
            REGDB_E_CLASSNOTREG or CO_E_CLASSSTRING =>
                Localization.Localizer.T("Outlook.Error.NotInstalled"),
            CO_E_SERVER_EXEC_FAILURE =>
                Localization.Localizer.T("Outlook.Error.ServerExecFailure"),
            E_ACCESSDENIED =>
                Localization.Localizer.T("Outlook.Error.AccessDenied"),
            E_ABORT =>
                Localization.Localizer.T("Outlook.Error.Aborted"),
            RPC_E_CALL_REJECTED or RPC_E_SERVERCALL_RETRYLATER =>
                Localization.Localizer.T("Outlook.Error.Busy"),
            RPC_S_SERVER_UNAVAILABLE or RPC_E_DISCONNECTED =>
                Localization.Localizer.T("Outlook.Error.Disconnected"),
            MAPI_E_NETWORK_ERROR =>
                Localization.Localizer.T("Outlook.Error.Network"),
            MAPI_E_NOT_FOUND =>
                Localization.Localizer.T("Outlook.Error.NotFound"),
            _ when ex is COMException => Localization.Localizer.T("Outlook.Error.Generic", hr.ToString("X8"), ex.Message),
            _ => ex.Message
        };
    }

    /// <summary>True se l'errore indica che la connessione a Outlook non è più valida.</summary>
    public static bool IsDisconnected(Exception ex) =>
        ex.HResult is RPC_S_SERVER_UNAVAILABLE or RPC_E_DISCONNECTED or CO_E_SERVER_EXEC_FAILURE
        || ex is InvalidComObjectException;
}

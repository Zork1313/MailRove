using System.Runtime.InteropServices;
using System.Text;

namespace MailRove.Infrastructure;

public interface IAppLogger
{
    void Info(string message);
    void Warn(string message, Exception? exception = null);
    void Error(string message, Exception? exception = null);
}

/// <summary>
/// Log diagnostico su file locale. Per scelta progettuale registra solo messaggi tecnici e tipo/codice delle eccezioni:
/// i chiamanti non devono mai passare corpo, oggetto o indirizzi delle email.
/// I file più vecchi di 14 giorni vengono eliminati.
/// </summary>
public sealed class FileLogger : IAppLogger
{
    private readonly string _directory;
    private readonly object _sync = new();

    public FileLogger(string directory)
    {
        _directory = directory;
        try
        {
            Directory.CreateDirectory(directory);
            foreach (var f in Directory.EnumerateFiles(directory, "app-*.log"))
                if (File.GetLastWriteTime(f) < DateTime.Now.AddDays(-14)) File.Delete(f);
        }
        catch
        {
            // Il logging non deve mai bloccare l'applicazione.
        }
    }

    public void Info(string message) => Write("INFO", message, null);
    public void Warn(string message, Exception? exception = null) => Write("WARN", message, exception);
    public void Error(string message, Exception? exception = null) => Write("ERROR", message, exception);

    private void Write(string level, string message, Exception? ex)
    {
        try
        {
            var sb = new StringBuilder();
            sb.Append(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff")).Append(" [").Append(level).Append("] ").Append(message);
            if (ex is not null)
            {
                // Solo tipo e codice HRESULT: i messaggi COM possono includere nomi di cartelle o altri dati.
                sb.Append(" | ").Append(ex.GetType().Name).Append(" HRESULT=0x").Append(ex.HResult.ToString("X8"));
                if (ex is not COMException && ex.TargetSite is not null)
                    sb.Append(" at ").Append(ex.TargetSite.DeclaringType?.Name).Append('.').Append(ex.TargetSite.Name);
            }
            sb.AppendLine();
            var path = Path.Combine(_directory, $"app-{DateTime.Now:yyyyMMdd}.log");
            lock (_sync) File.AppendAllText(path, sb.ToString(), Encoding.UTF8);
        }
        catch
        {
            // ignorato
        }
    }
}

public sealed class NullLogger : IAppLogger
{
    public static readonly NullLogger Instance = new();
    public void Info(string message) { }
    public void Warn(string message, Exception? exception = null) { }
    public void Error(string message, Exception? exception = null) { }
}

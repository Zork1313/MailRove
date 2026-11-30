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
/// Diagnostic log in a local file. By design it records only technical messages and exception types/codes:
/// callers must never pass email bodies, subjects or addresses.
/// Files older than 14 days are deleted.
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
            // Logging must never break the application.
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
                // Type and HRESULT only: COM messages may include folder names or other data.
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
            // ignored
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

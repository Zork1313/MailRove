using System.Text.Json;
using System.Text.Json.Serialization;
using MailRove.Infrastructure;

namespace MailRove.Configuration;

public static class AppPaths
{
    /// <summary>%LOCALAPPDATA%\MailRove</summary>
    public static string Root { get; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MailRove");

    public static string Settings => Path.Combine(Root, "settings.json");
    public static string Presets => Path.Combine(Root, "presets.json");
    public static string Logs => Path.Combine(Root, "logs");
}

public static class JsonDefaults
{
    public static JsonSerializerOptions Options { get; } = Create();

    private static JsonSerializerOptions Create()
    {
        var o = new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            AllowTrailingCommas = true,
            ReadCommentHandling = JsonCommentHandling.Skip,
            NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
        };
        o.Converters.Add(new JsonStringEnumConverter());
        return o;
    }
}

/// <summary>Lettura/scrittura atomica di file JSON locali. Un file corrotto viene rinominato in .bak.</summary>
public sealed class JsonFileStore<T> where T : class, new()
{
    private readonly string _path;
    private readonly IAppLogger _logger;
    private readonly object _sync = new();

    public JsonFileStore(string path, IAppLogger logger)
    {
        _path = path;
        _logger = logger;
    }

    public string FilePath => _path;

    public T Load()
    {
        lock (_sync)
        {
            try
            {
                if (!File.Exists(_path)) return new T();
                var json = File.ReadAllText(_path);
                return JsonSerializer.Deserialize<T>(json, JsonDefaults.Options) ?? new T();
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException or InvalidOperationException)
            {
                _logger.Warn($"File di configurazione non valido ({Path.GetFileName(_path)}): ripristino dei valori predefiniti", ex);
                try { File.Copy(_path, _path + ".bak", overwrite: true); } catch { /* ignorato */ }
                return new T();
            }
            catch (IOException ex)
            {
                _logger.Warn($"Impossibile leggere {Path.GetFileName(_path)}", ex);
                return new T();
            }
        }
    }

    public void Save(T value)
    {
        lock (_sync)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var temp = _path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(value, JsonDefaults.Options));
            File.Move(temp, _path, overwrite: true);
        }
    }
}

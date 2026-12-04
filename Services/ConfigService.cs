using System.Text.Json;
using TraductorRapido.Models;

namespace TraductorRapido.Services;

/// <summary>
/// Gestiona la carga y guardado portable de config.json junto al ejecutable.
/// </summary>
public sealed class ConfigService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private readonly object _sync = new();

    public string ConfigPath { get; }

    public ConfigService(string? baseDirectory = null)
    {
        string resolvedDir = !string.IsNullOrWhiteSpace(baseDirectory)
            ? baseDirectory
            : Path.GetDirectoryName(Environment.ProcessPath) ?? AppContext.BaseDirectory;

        ConfigPath = Path.Combine(resolvedDir, "config.json");
    }

    public AppConfig Load()
    {
        lock (_sync)
        {
            if (!File.Exists(ConfigPath))
            {
                var defaults = new AppConfig();
                TrySaveInternal(defaults);
                return defaults;
            }

            try
            {
                string json = File.ReadAllText(ConfigPath);
                var config = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions) ?? new AppConfig();
                config.Normalize();
                return config;
            }
            catch
            {
                var fallback = new AppConfig();
                TrySaveInternal(fallback);
                return fallback;
            }
        }
    }

    public void Save(AppConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        lock (_sync)
        {
            config.Normalize();
            WriteInternal(config);
        }
    }

    private void TrySaveInternal(AppConfig config)
    {
        try
        {
            WriteInternal(config);
        }
        catch
        {
            // Ignora errores si la carpeta del ejecutable es de solo lectura.
        }
    }

    private void WriteInternal(AppConfig config)
    {
        string? directory = Path.GetDirectoryName(ConfigPath);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        string json = JsonSerializer.Serialize(config, JsonOptions);
        string tempPath = ConfigPath + ".tmp";

        try
        {
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, ConfigPath, overwrite: true);
        }
        catch
        {
            File.WriteAllText(ConfigPath, json);
        }
        finally
        {
            if (File.Exists(tempPath))
            {
                try
                {
                    File.Delete(tempPath);
                }
                catch
                {
                    // Limpieza mejor esfuerzo del archivo temporal.
                }
            }
        }
    }
}

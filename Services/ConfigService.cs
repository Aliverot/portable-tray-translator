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
    private AppConfig? _cachedConfig;
    private DateTime? _cachedLastWriteUtc;

    public string ConfigPath { get; }
    public string CorruptBackupPath => ConfigPath + ".corrupt.bak";
    public string? LastLoadWarning { get; private set; }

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
                var defaults = CreateNormalizedDefaults();
                TrySaveInternal(defaults);
                _cachedConfig = defaults.Clone();
                _cachedLastWriteUtc = TryGetLastWriteTimeUtc(ConfigPath);
                LastLoadWarning = null;
                return defaults.Clone();
            }

            DateTime? diskWriteUtc = TryGetLastWriteTimeUtc(ConfigPath);
            if (_cachedConfig is not null &&
                diskWriteUtc.HasValue &&
                _cachedLastWriteUtc.HasValue &&
                diskWriteUtc.Value == _cachedLastWriteUtc.Value)
            {
                return _cachedConfig.Clone();
            }

            try
            {
                string json = File.ReadAllText(ConfigPath);
                AppConfig? config = JsonSerializer.Deserialize<AppConfig>(json, JsonOptions);
                if (config is null)
                {
                    throw new JsonException("El archivo config.json está vacío o contiene null.");
                }

                config.Normalize();
                _cachedConfig = config.Clone();
                _cachedLastWriteUtc = diskWriteUtc ?? TryGetLastWriteTimeUtc(ConfigPath);
                LastLoadWarning = null;
                return config.Clone();
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Bloqueo transitorio (antivirus/OneDrive): devolver copia en memoria sin escribir disco.
                LastLoadWarning = "config.json bloqueado temporalmente; usando configuración en memoria.";
                return (_cachedConfig ?? CreateNormalizedDefaults()).Clone();
            }
            catch (JsonException)
            {
                // JSON corrupto: no sobrescribir config.json; respaldar en .corrupt.bak y operar en memoria.
                TryBackupCorruptFile();
                _cachedConfig ??= CreateNormalizedDefaults();
                _cachedLastWriteUtc = diskWriteUtc;
                LastLoadWarning = "config.json dañado (respaldado en config.json.corrupt.bak); usando valores en memoria.";
                return _cachedConfig.Clone();
            }
        }
    }

    public void Save(AppConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);

        lock (_sync)
        {
            config.Normalize();
            AppConfig toWrite = config.Clone();
            WriteInternal(toWrite);
            _cachedConfig = toWrite.Clone();
            _cachedLastWriteUtc = TryGetLastWriteTimeUtc(ConfigPath);
            LastLoadWarning = null;
        }
    }

    private static AppConfig CreateNormalizedDefaults()
    {
        var defaults = new AppConfig();
        defaults.Normalize();
        return defaults;
    }

    private static DateTime? TryGetLastWriteTimeUtc(string path)
    {
        try
        {
            return File.Exists(path) ? File.GetLastWriteTimeUtc(path) : null;
        }
        catch
        {
            return null;
        }
    }

    private void TryBackupCorruptFile()
    {
        try
        {
            File.Copy(ConfigPath, CorruptBackupPath, overwrite: true);
        }
        catch
        {
            // Mejor esfuerzo si la carpeta es de solo lectura o el archivo está bloqueado.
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

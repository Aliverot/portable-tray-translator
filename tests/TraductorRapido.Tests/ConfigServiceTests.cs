using TraductorRapido.Models;
using TraductorRapido.Services;
using Xunit;

namespace TraductorRapido.Tests;

public sealed class ConfigServiceTests : IDisposable
{
    private readonly string _tempDir;

    public ConfigServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "TraductorRapidoTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
            {
                Directory.Delete(_tempDir, recursive: true);
            }
        }
        catch
        {
            // Limpieza mejor esfuerzo.
        }
    }

    [Fact]
    public void Load_WhenMissing_CreatesNormalizedDefaultConfig()
    {
        var service = new ConfigService(_tempDir);
        AppConfig cfg = service.Load();

        Assert.True(File.Exists(service.ConfigPath));
        Assert.Equal("Auto", cfg.SelectedProvider);
        Assert.Equal("auto", cfg.SourceLanguage);
        Assert.Equal("es", cfg.TargetLanguage);
        Assert.Null(service.LastLoadWarning);
    }

    [Fact]
    public void Load_WhenJsonCorrupt_DoesNotOverwriteAndCreatesBackup()
    {
        var service = new ConfigService(_tempDir);
        const string corruptContent = "{ \"selectedProvider\": \"DeepL\", CORRUPT_JSON ";
        File.WriteAllText(service.ConfigPath, corruptContent);

        AppConfig loaded = service.Load();

        Assert.Equal(corruptContent, File.ReadAllText(service.ConfigPath));
        Assert.True(File.Exists(service.CorruptBackupPath));
        Assert.Equal(corruptContent, File.ReadAllText(service.CorruptBackupPath));
        Assert.False(string.IsNullOrWhiteSpace(service.LastLoadWarning));
        Assert.Equal("Auto", loaded.SelectedProvider);
    }

    [Fact]
    public void Load_WhenFileLocked_ReturnsCachedCloneWithoutOverwriting()
    {
        var service = new ConfigService(_tempDir);
        service.Save(new AppConfig
        {
            SelectedProvider = "Google",
            DeepLApiKey = "secret-key:fx"
        });

        // Forzar nueva lectura modificando timestamp mientras está bloqueado exclusivamente.
        using (var lockStream = new FileStream(service.ConfigPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            File.SetLastWriteTimeUtc(service.ConfigPath, DateTime.UtcNow.AddSeconds(5));
            AppConfig loaded = service.Load();

            Assert.Equal("Google", loaded.SelectedProvider);
            Assert.Equal("secret-key:fx", loaded.DeepLApiKey);
            Assert.False(string.IsNullOrWhiteSpace(service.LastLoadWarning));
        }

        // El archivo en disco sigue intacto.
        string rawDisk = File.ReadAllText(service.ConfigPath);
        Assert.Contains("secret-key:fx", rawDisk);
    }

    [Fact]
    public void LoadAndSave_ReturnAndStoreImmutableClones()
    {
        var service = new ConfigService(_tempDir);
        var original = new AppConfig
        {
            SelectedProvider = "deepl",
            DeepLApiKey = "key-1:fx"
        };
        service.Save(original);

        // Mutar el objeto pasado a Save no debe afectar el caché interno.
        original.DeepLApiKey = "mutated-after-save";

        AppConfig firstLoad = service.Load();
        Assert.Equal("DeepL", firstLoad.SelectedProvider);
        Assert.Equal("key-1:fx", firstLoad.DeepLApiKey);

        // Mutar el objeto devuelto por Load no debe afectar futuras lecturas.
        firstLoad.DeepLApiKey = "mutated-after-load";

        AppConfig secondLoad = service.Load();
        Assert.Equal("key-1:fx", secondLoad.DeepLApiKey);
    }

    [Theory]
    [InlineData("deepl", "DeepL")]
    [InlineData("DeepL (API)", "DeepL")]
    [InlineData("AZURE", "Azure")]
    [InlineData("google", "Google")]
    [InlineData("mymemory", "MyMemory")]
    [InlineData("lingva", "Lingva")]
    [InlineData("desconocido", "Auto")]
    [InlineData("", "Auto")]
    public void AppConfig_Normalize_CanonicalizesSelectedProvider(string input, string expected)
    {
        var cfg = new AppConfig { SelectedProvider = input };
        cfg.Normalize();
        Assert.Equal(expected, cfg.SelectedProvider);
    }
}

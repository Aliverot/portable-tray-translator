namespace TraductorRapido.Models;

/// <summary>
/// Configuración portable almacenada junto al ejecutable en config.json.
/// </summary>
public sealed class AppConfig
{
    public string SelectedProvider { get; set; } = "Auto";
    public string SourceLanguage { get; set; } = LanguageCatalog.AutoCode;
    public string TargetLanguage { get; set; } = "es";
    public string DeepLApiKey { get; set; } = string.Empty;
    public string AzureApiKey { get; set; } = string.Empty;
    public string AzureRegion { get; set; } = string.Empty;
    public string MyMemoryEmail { get; set; } = string.Empty;

    public void Normalize()
    {
        SelectedProvider = ProviderModeHelper.ToConfigKey(ProviderModeHelper.FromConfigKey(SelectedProvider));

        LanguageOption? source = LanguageCatalog.FindByCode(SourceLanguage);
        SourceLanguage = source is not null ? source.Code : LanguageCatalog.AutoCode;

        LanguageOption? target = LanguageCatalog.FindByCode(TargetLanguage);
        TargetLanguage = target is not null && !string.Equals(target.Code, LanguageCatalog.AutoCode, StringComparison.OrdinalIgnoreCase)
            ? target.Code
            : "es";

        DeepLApiKey = DeepLApiKey?.Trim() ?? string.Empty;
        AzureApiKey = AzureApiKey?.Trim() ?? string.Empty;
        AzureRegion = AzureRegion?.Trim() ?? string.Empty;
        MyMemoryEmail = MyMemoryEmail?.Trim() ?? string.Empty;
    }

    public AppConfig Clone()
    {
        return new AppConfig
        {
            SelectedProvider = SelectedProvider,
            SourceLanguage = SourceLanguage,
            TargetLanguage = TargetLanguage,
            DeepLApiKey = DeepLApiKey,
            AzureApiKey = AzureApiKey,
            AzureRegion = AzureRegion,
            MyMemoryEmail = MyMemoryEmail
        };
    }
}

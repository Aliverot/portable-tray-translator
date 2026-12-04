using System.Text;
using System.Text.Json;
using TraductorRapido.Models;

namespace TraductorRapido.Providers;

public sealed class AzureTranslateProvider : ITranslationProvider
{
    private readonly HttpClient _httpClient;

    public AzureTranslateProvider(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public string Id => "azure";
    public string DisplayName => "Azure";
    public bool RequiresApiKey => true;

    public bool IsConfigured(AppConfig config) => !string.IsNullOrWhiteSpace(config.AzureApiKey);

    public bool SupportsLanguagePair(string sourceLanguage, string targetLanguage)
    {
        return LanguageCatalog.IsSupportedBy(sourceLanguage, ProviderSupport.Azure, allowAuto: true) &&
               LanguageCatalog.IsSupportedBy(targetLanguage, ProviderSupport.Azure);
    }

    public async Task<TranslationResult> TranslateAsync(TranslationRequest request, AppConfig config, CancellationToken ct)
    {
        if (!IsConfigured(config))
        {
            throw new TranslationProviderException(DisplayName, ProviderFailureKind.MissingApiKey, "Falta la API key de Azure.");
        }

        bool isAutoSource = string.Equals(request.SourceLanguage, LanguageCatalog.AutoCode, StringComparison.OrdinalIgnoreCase);
        string? azureSource = isAutoSource ? null : LanguageCatalog.ToAzureCode(request.SourceLanguage);
        string? azureTarget = LanguageCatalog.ToAzureCode(request.TargetLanguage);

        if ((!isAutoSource && azureSource is null) || azureTarget is null)
        {
            throw new TranslationProviderException(DisplayName, ProviderFailureKind.UnsupportedLanguage, "Idioma no soportado por Azure.");
        }

        string url =
            $"https://api.cognitive.microsofttranslator.com/translate?api-version=3.0&to={Uri.EscapeDataString(azureTarget)}";
        if (azureSource is not null)
        {
            url += $"&from={Uri.EscapeDataString(azureSource)}";
        }

        string payload = JsonSerializer.Serialize(new[]
        {
            new { Text = request.Text }
        });

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, url);
        httpRequest.Headers.TryAddWithoutValidation("Ocp-Apim-Subscription-Key", config.AzureApiKey.Trim());
        if (!string.IsNullOrWhiteSpace(config.AzureRegion))
        {
            httpRequest.Headers.TryAddWithoutValidation("Ocp-Apim-Subscription-Region", config.AzureRegion.Trim());
        }
        httpRequest.Content = new StringContent(payload, Encoding.UTF8, "application/json");

        string json = await ProviderHttpHelper.SendAndReadStringAsync(
            _httpClient,
            httpRequest,
            DisplayName,
            treat403AsAuthError: false,
            ct).ConfigureAwait(false);

        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;

            if (root.ValueKind != JsonValueKind.Array || root.GetArrayLength() == 0)
            {
                throw new TranslationProviderException(DisplayName, ProviderFailureKind.InvalidResponse, "Respuesta vacía de Azure.");
            }

            JsonElement firstItem = root[0];
            if (!firstItem.TryGetProperty("translations", out JsonElement translations) ||
                translations.ValueKind != JsonValueKind.Array ||
                translations.GetArrayLength() == 0)
            {
                throw new TranslationProviderException(DisplayName, ProviderFailureKind.InvalidResponse, "Sin traducciones en Azure.");
            }

            JsonElement firstTranslation = translations[0];
            string translated = firstTranslation.TryGetProperty("text", out JsonElement textElem) && textElem.ValueKind == JsonValueKind.String
                ? (textElem.GetString() ?? string.Empty).Trim()
                : string.Empty;

            if (string.IsNullOrWhiteSpace(translated))
            {
                throw new TranslationProviderException(DisplayName, ProviderFailureKind.InvalidResponse, "Traducción vacía.");
            }

            string detected = request.SourceLanguage;
            if (firstItem.TryGetProperty("detectedLanguage", out JsonElement detObj) &&
                detObj.ValueKind == JsonValueKind.Object &&
                detObj.TryGetProperty("language", out JsonElement langElem) &&
                langElem.ValueKind == JsonValueKind.String)
            {
                detected = ProviderHttpHelper.NormalizeLanguageCode(langElem.GetString(), request.SourceLanguage);
            }

            return new TranslationResult(translated, DisplayName, detected, request.TargetLanguage);
        }
        catch (JsonException ex)
        {
            throw new TranslationProviderException(DisplayName, ProviderFailureKind.InvalidResponse, "JSON inválido de Azure.", null, ex);
        }
    }
}

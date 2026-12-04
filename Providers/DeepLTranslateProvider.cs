using System.Text;
using System.Text.Json;
using TraductorRapido.Models;

namespace TraductorRapido.Providers;

public sealed class DeepLTranslateProvider : ITranslationProvider
{
    private readonly HttpClient _httpClient;

    public DeepLTranslateProvider(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public string Id => "deepl";
    public string DisplayName => "DeepL";
    public bool RequiresApiKey => true;

    public bool IsConfigured(AppConfig config) => !string.IsNullOrWhiteSpace(config.DeepLApiKey);

    public bool SupportsLanguagePair(string sourceLanguage, string targetLanguage)
    {
        bool sourceOk = string.Equals(sourceLanguage, LanguageCatalog.AutoCode, StringComparison.OrdinalIgnoreCase) ||
                        LanguageCatalog.ToDeepLSourceCode(sourceLanguage) is not null;
        return sourceOk && LanguageCatalog.ToDeepLTargetCode(targetLanguage) is not null;
    }

    public async Task<TranslationResult> TranslateAsync(TranslationRequest request, AppConfig config, CancellationToken ct)
    {
        if (!IsConfigured(config))
        {
            throw new TranslationProviderException(DisplayName, ProviderFailureKind.MissingApiKey, "Falta la API key de DeepL.");
        }

        bool isAutoSource = string.Equals(request.SourceLanguage, LanguageCatalog.AutoCode, StringComparison.OrdinalIgnoreCase);
        string? sourceLang = isAutoSource ? null : LanguageCatalog.ToDeepLSourceCode(request.SourceLanguage);
        string? targetLang = LanguageCatalog.ToDeepLTargetCode(request.TargetLanguage);

        if ((!isAutoSource && sourceLang is null) || targetLang is null)
        {
            throw new TranslationProviderException(DisplayName, ProviderFailureKind.UnsupportedLanguage, "Idioma no soportado por DeepL.");
        }

        string apiKey = config.DeepLApiKey.Trim();
        var bodyObj = new Dictionary<string, object>
        {
            ["text"] = new[] { request.Text },
            ["target_lang"] = targetLang
        };
        if (sourceLang is not null)
        {
            bodyObj["source_lang"] = sourceLang;
        }

        string payload = JsonSerializer.Serialize(bodyObj);
        string endpoint = apiKey.EndsWith(":fx", StringComparison.OrdinalIgnoreCase)
            ? "https://api-free.deepl.com/v2/translate"
            : "https://api.deepl.com/v2/translate";

        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, endpoint);
        httpRequest.Headers.TryAddWithoutValidation("Authorization", $"DeepL-Auth-Key {apiKey}");
        httpRequest.Content = new StringContent(payload, Encoding.UTF8, "application/json");

        string json = await ProviderHttpHelper.SendAndReadStringAsync(
            _httpClient,
            httpRequest,
            DisplayName,
            treat403AsAuthError: true,
            ct).ConfigureAwait(false);

        try
        {
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;

            if (!root.TryGetProperty("translations", out JsonElement translations) ||
                translations.ValueKind != JsonValueKind.Array ||
                translations.GetArrayLength() == 0)
            {
                throw new TranslationProviderException(DisplayName, ProviderFailureKind.InvalidResponse, "Sin resultados en DeepL.");
            }

            JsonElement first = translations[0];
            string translated = first.TryGetProperty("text", out JsonElement textElem) && textElem.ValueKind == JsonValueKind.String
                ? (textElem.GetString() ?? string.Empty).Trim()
                : string.Empty;

            if (string.IsNullOrWhiteSpace(translated))
            {
                throw new TranslationProviderException(DisplayName, ProviderFailureKind.InvalidResponse, "Traducción vacía.");
            }

            string detected = request.SourceLanguage;
            if (first.TryGetProperty("detected_source_language", out JsonElement detElem) &&
                detElem.ValueKind == JsonValueKind.String)
            {
                detected = ProviderHttpHelper.NormalizeLanguageCode(detElem.GetString(), request.SourceLanguage);
            }

            return new TranslationResult(translated, DisplayName, detected, request.TargetLanguage);
        }
        catch (JsonException ex)
        {
            throw new TranslationProviderException(DisplayName, ProviderFailureKind.InvalidResponse, "JSON inválido de DeepL.", null, ex);
        }
    }
}

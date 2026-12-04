using System.Text.Json;
using TraductorRapido.Models;

namespace TraductorRapido.Providers;

public sealed class LingvaTranslateProvider : ITranslationProvider
{
    private readonly HttpClient _httpClient;

    public LingvaTranslateProvider(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public string Id => "lingva";
    public string DisplayName => "Lingva";
    public bool RequiresApiKey => false;

    public bool IsConfigured(AppConfig config) => true;

    public bool SupportsLanguagePair(string sourceLanguage, string targetLanguage)
    {
        return LanguageCatalog.IsSupportedBy(sourceLanguage, ProviderSupport.Lingva, allowAuto: true) &&
               LanguageCatalog.IsSupportedBy(targetLanguage, ProviderSupport.Lingva);
    }

    public async Task<TranslationResult> TranslateAsync(TranslationRequest request, AppConfig config, CancellationToken ct)
    {
        string source = LanguageCatalog.ToLingvaCode(request.SourceLanguage);
        string target = LanguageCatalog.ToLingvaCode(request.TargetLanguage);

        bool hasSlash = request.Text.Contains('/');
        bool hadFullWidthSlash = request.Text.Contains('\uFF0F');
        string safeText = hasSlash ? request.Text.Replace('/', '\uFF0F') : request.Text;

        string url =
            $"https://lingva.ml/api/v1/{Uri.EscapeDataString(source)}/{Uri.EscapeDataString(target)}/{Uri.EscapeDataString(safeText)}";

        using var httpRequest = new HttpRequestMessage(HttpMethod.Get, url);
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

            if (root.TryGetProperty("error", out JsonElement errorElem) && errorElem.ValueKind == JsonValueKind.String)
            {
                throw new TranslationProviderException(
                    DisplayName,
                    ProviderFailureKind.InvalidResponse,
                    errorElem.GetString() ?? "Error en Lingva.");
            }

            if (!root.TryGetProperty("translation", out JsonElement translationElem) ||
                translationElem.ValueKind != JsonValueKind.String)
            {
                throw new TranslationProviderException(DisplayName, ProviderFailureKind.InvalidResponse, "Sin campo 'translation'.");
            }

            string translated = (translationElem.GetString() ?? string.Empty).Trim();
            if (hasSlash && !hadFullWidthSlash)
            {
                translated = translated.Replace('\uFF0F', '/');
            }

            if (string.IsNullOrWhiteSpace(translated))
            {
                throw new TranslationProviderException(DisplayName, ProviderFailureKind.InvalidResponse, "Traducción vacía.");
            }

            string detected = request.SourceLanguage;
            if (root.TryGetProperty("info", out JsonElement infoElem) &&
                infoElem.ValueKind == JsonValueKind.Object &&
                infoElem.TryGetProperty("detectedSource", out JsonElement detElem) &&
                detElem.ValueKind == JsonValueKind.String)
            {
                detected = ProviderHttpHelper.NormalizeLanguageCode(detElem.GetString(), request.SourceLanguage);
            }

            return new TranslationResult(translated, DisplayName, detected, request.TargetLanguage);
        }
        catch (JsonException ex)
        {
            throw new TranslationProviderException(DisplayName, ProviderFailureKind.InvalidResponse, "JSON inválido de Lingva.", null, ex);
        }
    }
}

using System.Net;
using System.Text;
using System.Text.Json;
using TraductorRapido.Models;

namespace TraductorRapido.Providers;

public sealed class MyMemoryTranslateProvider : ITranslationProvider
{
    private const int MaxUtf8QueryBytes = 500;
    private readonly HttpClient _httpClient;

    public MyMemoryTranslateProvider(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public string Id => "mymemory";
    public string DisplayName => "MyMemory";
    public bool RequiresApiKey => false;

    public bool IsConfigured(AppConfig config) => true;

    public bool SupportsLanguagePair(string sourceLanguage, string targetLanguage)
    {
        return LanguageCatalog.IsSupportedBy(sourceLanguage, ProviderSupport.MyMemory, allowAuto: true) &&
               LanguageCatalog.IsSupportedBy(targetLanguage, ProviderSupport.MyMemory);
    }

    public async Task<TranslationResult> TranslateAsync(TranslationRequest request, AppConfig config, CancellationToken ct)
    {
        if (Encoding.UTF8.GetByteCount(request.Text) > MaxUtf8QueryBytes)
        {
            throw new TranslationProviderException(
                DisplayName,
                ProviderFailureKind.RateLimitOrQuota,
                "Texto supera el límite de 500 bytes de MyMemory.");
        }

        string resolvedSource = string.Equals(request.SourceLanguage, LanguageCatalog.AutoCode, StringComparison.OrdinalIgnoreCase)
            ? Services.LanguageDetector.DetectFallbackSourceForMyMemory(request.Text, request.TargetLanguage)
            : request.SourceLanguage;

        string mmSource = LanguageCatalog.ToMyMemoryCode(resolvedSource);
        string mmTarget = LanguageCatalog.ToMyMemoryCode(request.TargetLanguage);
        string langPair = $"{mmSource}|{mmTarget}";
        string url =
            $"https://api.mymemory.translated.net/get?q={Uri.EscapeDataString(request.Text)}&langpair={Uri.EscapeDataString(langPair)}";

        if (!string.IsNullOrWhiteSpace(config.MyMemoryEmail))
        {
            url += $"&de={Uri.EscapeDataString(config.MyMemoryEmail.Trim())}";
        }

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

            bool quotaFinished = root.TryGetProperty("quotaFinished", out JsonElement quotaElem) &&
                                 quotaElem.ValueKind == JsonValueKind.True;

            int responseStatus = ParseResponseStatus(root);
            string? translatedRaw = null;
            if (root.TryGetProperty("responseData", out JsonElement dataElem) &&
                dataElem.ValueKind == JsonValueKind.Object &&
                dataElem.TryGetProperty("translatedText", out JsonElement textElem) &&
                textElem.ValueKind == JsonValueKind.String)
            {
                translatedRaw = textElem.GetString();
            }

            if (quotaFinished || responseStatus == 429 || responseStatus == 403 ||
                IsQuotaOrLimitWarning(translatedRaw))
            {
                throw new TranslationProviderException(
                    DisplayName,
                    ProviderFailureKind.RateLimitOrQuota,
                    "Límite diario o de caracteres excedido en MyMemory.");
            }

            if (responseStatus != 0 && responseStatus != 200)
            {
                string detail = root.TryGetProperty("responseDetails", out JsonElement det) && det.ValueKind == JsonValueKind.String
                    ? det.GetString() ?? $"Estado {responseStatus}"
                    : $"Estado {responseStatus}";

                throw new TranslationProviderException(DisplayName, ProviderFailureKind.InvalidResponse, detail);
            }

            string decoded = WebUtility.HtmlDecode(translatedRaw ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(decoded))
            {
                throw new TranslationProviderException(DisplayName, ProviderFailureKind.InvalidResponse, "Traducción vacía.");
            }

            return new TranslationResult(decoded, DisplayName, resolvedSource, request.TargetLanguage);
        }
        catch (JsonException ex)
        {
            throw new TranslationProviderException(DisplayName, ProviderFailureKind.InvalidResponse, "JSON inválido de MyMemory.", null, ex);
        }
    }

    private static int ParseResponseStatus(JsonElement root)
    {
        if (!root.TryGetProperty("responseStatus", out JsonElement statusElem))
        {
            return 0;
        }

        if (statusElem.ValueKind == JsonValueKind.Number && statusElem.TryGetInt32(out int num))
        {
            return num;
        }

        if (statusElem.ValueKind == JsonValueKind.String &&
            int.TryParse(statusElem.GetString(), out int parsed))
        {
            return parsed;
        }

        return 0;
    }

    private static bool IsQuotaOrLimitWarning(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        return text.StartsWith("MYMEMORY WARNING:", StringComparison.OrdinalIgnoreCase) ||
               text.StartsWith("QUERY LENGTH LIMIT EXCEEDED", StringComparison.OrdinalIgnoreCase);
    }
}

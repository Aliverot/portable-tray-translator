using System.Text;
using System.Text.Json;
using TraductorRapido.Models;

namespace TraductorRapido.Providers;

public sealed class GoogleTranslateProvider : ITranslationProvider
{
    private readonly HttpClient _httpClient;

    public GoogleTranslateProvider(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public string Id => "google";
    public string DisplayName => "Google";
    public bool RequiresApiKey => false;

    public bool IsConfigured(AppConfig config) => true;

    public bool SupportsLanguagePair(string sourceLanguage, string targetLanguage)
    {
        return LanguageCatalog.IsSupportedBy(sourceLanguage, ProviderSupport.Google, allowAuto: true) &&
               LanguageCatalog.IsSupportedBy(targetLanguage, ProviderSupport.Google);
    }

    public async Task<TranslationResult> TranslateAsync(TranslationRequest request, AppConfig config, CancellationToken ct)
    {
        string sl = LanguageCatalog.ToGoogleCode(request.SourceLanguage);
        string tl = LanguageCatalog.ToGoogleCode(request.TargetLanguage);

        using HttpRequestMessage httpRequest = CreateHttpRequest(sl, tl, request.Text);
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
                throw new TranslationProviderException(DisplayName, ProviderFailureKind.InvalidResponse, "Respuesta JSON inesperada.");
            }

            JsonElement segments = root[0];
            if (segments.ValueKind != JsonValueKind.Array)
            {
                throw new TranslationProviderException(DisplayName, ProviderFailureKind.InvalidResponse, "Sin segmentos traducidos.");
            }

            var sb = new StringBuilder();
            foreach (JsonElement segment in segments.EnumerateArray())
            {
                if (segment.ValueKind == JsonValueKind.Array && segment.GetArrayLength() > 0)
                {
                    string? piece = segment[0].GetString();
                    if (!string.IsNullOrEmpty(piece))
                    {
                        sb.Append(piece);
                    }
                }
            }

            string translated = sb.ToString().Trim();
            if (string.IsNullOrWhiteSpace(translated))
            {
                throw new TranslationProviderException(DisplayName, ProviderFailureKind.InvalidResponse, "Traducción vacía.");
            }

            string detected = request.SourceLanguage;
            if (root.GetArrayLength() > 2 && root[2].ValueKind == JsonValueKind.String)
            {
                detected = ProviderHttpHelper.NormalizeLanguageCode(root[2].GetString(), request.SourceLanguage);
            }

            return new TranslationResult(translated, DisplayName, detected, request.TargetLanguage);
        }
        catch (JsonException ex)
        {
            throw new TranslationProviderException(DisplayName, ProviderFailureKind.InvalidResponse, "JSON inválido de Google.", null, ex);
        }
    }

    private static HttpRequestMessage CreateHttpRequest(string sl, string tl, string text)
    {
        const int maxGetLength = 1200;
        string baseUrl =
            $"https://translate.googleapis.com/translate_a/single?client=gtx&sl={Uri.EscapeDataString(sl)}&tl={Uri.EscapeDataString(tl)}&dt=t";

        if (text.Length <= maxGetLength)
        {
            return new HttpRequestMessage(HttpMethod.Get, $"{baseUrl}&q={Uri.EscapeDataString(text)}");
        }

        var postRequest = new HttpRequestMessage(HttpMethod.Post, baseUrl)
        {
            Content = new FormUrlEncodedContent([new KeyValuePair<string, string>("q", text)])
        };
        return postRequest;
    }
}

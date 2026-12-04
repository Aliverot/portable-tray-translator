using TraductorRapido.Models;

namespace TraductorRapido.Providers;

public interface ITranslationProvider
{
    string Id { get; }
    string DisplayName { get; }
    bool RequiresApiKey { get; }
    bool IsConfigured(AppConfig config);
    bool SupportsLanguagePair(string sourceLanguage, string targetLanguage);
    Task<TranslationResult> TranslateAsync(TranslationRequest request, AppConfig config, CancellationToken ct);
}

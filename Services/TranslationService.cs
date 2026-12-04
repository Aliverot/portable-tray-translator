using System.Text.Json;
using TraductorRapido.Models;
using TraductorRapido.Providers;

namespace TraductorRapido.Services;

/// <summary>
/// Orquestador multi-motor con prioridad configurable, caché LRU, presupuesto de tiempo global y respaldo automático (fallback).
/// </summary>
public sealed class TranslationService
{
    private static readonly TimeSpan PerProviderTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan OverallBudgetTimeout = TimeSpan.FromSeconds(22);

    private readonly IReadOnlyList<ITranslationProvider> _providers;
    private readonly TranslationCache _cache = new(capacity: 64);

    public TranslationService(HttpClient httpClient)
        : this(
        [
            new GoogleTranslateProvider(httpClient),
            new MyMemoryTranslateProvider(httpClient),
            new LingvaTranslateProvider(httpClient),
            new DeepLTranslateProvider(httpClient),
            new AzureTranslateProvider(httpClient)
        ])
    {
    }

    public TranslationService(IEnumerable<ITranslationProvider> providers)
    {
        _providers = providers.ToList();
    }

    public void ClearCache() => _cache.Clear();

    public bool IsProviderConfigured(ProviderMode mode, AppConfig config)
    {
        if (mode == ProviderMode.Auto)
        {
            return true;
        }

        string providerId = ProviderModeHelper.ToProviderId(mode);
        ITranslationProvider? provider = _providers.FirstOrDefault(
            p => string.Equals(p.Id, providerId, StringComparison.OrdinalIgnoreCase));

        return provider is not null && provider.IsConfigured(config);
    }

    public async Task<TranslationResult> TranslateAsync(
        TranslationRequest request,
        ProviderMode mode,
        AppConfig config,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Text))
        {
            throw new ArgumentException("El texto a traducir no puede estar vacío.", nameof(request));
        }

        // Cortocircuito local cuando origen explícito == destino exacto.
        if (!string.Equals(request.SourceLanguage, LanguageCatalog.AutoCode, StringComparison.OrdinalIgnoreCase) &&
            string.Equals(request.SourceLanguage, request.TargetLanguage, StringComparison.OrdinalIgnoreCase))
        {
            return new TranslationResult(
                request.Text.Trim(),
                "Local",
                request.SourceLanguage,
                request.TargetLanguage);
        }

        var failureNotes = new List<string>();
        List<ITranslationProvider> candidates = BuildCandidateList(mode, config, request, failureNotes);

        if (candidates.Count == 0)
        {
            if (failureNotes.Count == 0)
            {
                failureNotes.Add("Ningún motor disponible soporta el par de idiomas seleccionado.");
            }
            throw new TranslationFailedException(failureNotes);
        }

        TranslationCache.CacheKey cacheKey = TranslationCache.CreateKey(mode, request);
        if (failureNotes.Count == 0 && _cache.TryGet(cacheKey, out TranslationResult cachedResult))
        {
            return cachedResult;
        }

        using var overallCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        overallCts.CancelAfter(OverallBudgetTimeout);

        foreach (ITranslationProvider provider in candidates)
        {
            ct.ThrowIfCancellationRequested();
            if (overallCts.IsCancellationRequested)
            {
                failureNotes.Add("Tiempo máximo global de traducción agotado.");
                break;
            }

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(overallCts.Token);
            timeoutCts.CancelAfter(PerProviderTimeout);

            try
            {
                TranslationResult result = await provider
                    .TranslateAsync(request, config, timeoutCts.Token)
                    .ConfigureAwait(false);

                if (SupportsCloudAutoDetection(provider.Id) &&
                    request.IsAutoDetectedDirection &&
                    !string.Equals(result.DetectedSourceLanguage, LanguageCatalog.AutoCode, StringComparison.OrdinalIgnoreCase) &&
                    LanguageCatalog.AreSameBaseLanguage(result.DetectedSourceLanguage, request.TargetLanguage))
                {
                    string correctedTarget = ResolveFallbackTarget(
                        request.TargetLanguage,
                        request.PreferredFallbackTargetLanguage);

                    if (provider.SupportsLanguagePair(result.DetectedSourceLanguage, correctedTarget))
                    {
                        var flippedRequest = new TranslationRequest(
                            request.Text,
                            result.DetectedSourceLanguage,
                            correctedTarget,
                            IsAutoDetectedDirection: false);

                        using var retryCts = CancellationTokenSource.CreateLinkedTokenSource(overallCts.Token);
                        retryCts.CancelAfter(PerProviderTimeout);

                        result = await provider
                            .TranslateAsync(flippedRequest, config, retryCts.Token)
                            .ConfigureAwait(false);
                    }
                }

                TranslationResult finalResult = result with
                {
                    UsedFallback = failureNotes.Count > 0,
                    FailureNotes = failureNotes.Count > 0 ? failureNotes : null
                };

                if (!finalResult.UsedFallback)
                {
                    _cache.Set(cacheKey, finalResult);
                }

                return finalResult;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException) when (overallCts.IsCancellationRequested)
            {
                failureNotes.Add($"{provider.DisplayName}: Tiempo máximo global agotado.");
                break;
            }
            catch (OperationCanceledException)
            {
                failureNotes.Add($"{provider.DisplayName}: Tiempo de espera agotado.");
            }
            catch (TranslationProviderException ex)
            {
                failureNotes.Add($"{provider.DisplayName}: {ex.Message}");
            }
            catch (UriFormatException ex)
            {
                failureNotes.Add($"{provider.DisplayName}: URL inválida ({ex.Message}).");
            }
            catch (HttpRequestException ex)
            {
                failureNotes.Add($"{provider.DisplayName}: Error de red ({ex.Message}).");
            }
            catch (JsonException)
            {
                failureNotes.Add($"{provider.DisplayName}: Respuesta JSON inválida.");
            }
        }

        throw new TranslationFailedException(failureNotes);
    }

    internal static string ResolveFallbackTarget(string currentTarget, string? preferredFallbackTarget)
    {
        if (!string.IsNullOrWhiteSpace(preferredFallbackTarget) &&
            !string.Equals(preferredFallbackTarget, LanguageCatalog.AutoCode, StringComparison.OrdinalIgnoreCase) &&
            LanguageCatalog.FindByCode(preferredFallbackTarget) is LanguageOption preferredOption &&
            !LanguageCatalog.AreSameBaseLanguage(preferredOption.Code, currentTarget))
        {
            return preferredOption.Code;
        }

        return LanguageCatalog.AreSameBaseLanguage(currentTarget, "es") ? "en" : "es";
    }

    private static bool SupportsCloudAutoDetection(string providerId)
    {
        return string.Equals(providerId, "google", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(providerId, "deepl", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(providerId, "azure", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(providerId, "lingva", StringComparison.OrdinalIgnoreCase);
    }

    private List<ITranslationProvider> BuildCandidateList(
        ProviderMode mode,
        AppConfig config,
        TranslationRequest request,
        List<string> failureNotes)
    {
        if (mode == ProviderMode.Auto)
        {
            var autoList = new List<ITranslationProvider>(_providers.Count);
            foreach (ITranslationProvider provider in _providers)
            {
                if ((!provider.RequiresApiKey || provider.IsConfigured(config)) &&
                    provider.SupportsLanguagePair(request.SourceLanguage, request.TargetLanguage))
                {
                    autoList.Add(provider);
                }
            }
            return autoList;
        }

        string selectedId = ProviderModeHelper.ToProviderId(mode);
        ITranslationProvider? selected = _providers.FirstOrDefault(
            p => string.Equals(p.Id, selectedId, StringComparison.OrdinalIgnoreCase));

        if (selected is null)
        {
            throw new TranslationFailedException(["Motor seleccionado no encontrado."]);
        }

        if (selected.RequiresApiKey && !selected.IsConfigured(config))
        {
            throw new TranslationProviderException(
                selected.DisplayName,
                ProviderFailureKind.MissingApiKey,
                $"Se requiere API key para {selected.DisplayName}.");
        }

        var list = new List<ITranslationProvider>(_providers.Count);
        if (selected.SupportsLanguagePair(request.SourceLanguage, request.TargetLanguage))
        {
            list.Add(selected);
        }
        else
        {
            failureNotes.Add($"{selected.DisplayName}: No soporta el par de idiomas seleccionado.");
        }

        foreach (ITranslationProvider provider in _providers)
        {
            if (ReferenceEquals(provider, selected))
            {
                continue;
            }

            if ((!provider.RequiresApiKey || provider.IsConfigured(config)) &&
                provider.SupportsLanguagePair(request.SourceLanguage, request.TargetLanguage))
            {
                list.Add(provider);
            }
        }

        return list;
    }
}

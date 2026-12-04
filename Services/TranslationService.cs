using System.Text.Json;
using TraductorRapido.Models;
using TraductorRapido.Providers;

namespace TraductorRapido.Services;

/// <summary>
/// Orquestador multi-motor con prioridad configurable y respaldo automático (fallback).
/// </summary>
public sealed class TranslationService
{
    private static readonly TimeSpan PerProviderTimeout = TimeSpan.FromSeconds(10);
    private readonly IReadOnlyList<ITranslationProvider> _providers;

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

        foreach (ITranslationProvider provider in candidates)
        {
            ct.ThrowIfCancellationRequested();

            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(PerProviderTimeout);

            try
            {
                TranslationResult result = await provider
                    .TranslateAsync(request, config, timeoutCts.Token)
                    .ConfigureAwait(false);

                if ((provider.Id == "google" || provider.Id == "deepl" || provider.Id == "azure") &&
                    request.IsAutoDetectedDirection &&
                    !string.Equals(result.DetectedSourceLanguage, LanguageCatalog.AutoCode, StringComparison.OrdinalIgnoreCase) &&
                    LanguageCatalog.AreSameBaseLanguage(result.DetectedSourceLanguage, request.TargetLanguage))
                {
                    string correctedTarget = LanguageCatalog.AreSameBaseLanguage(request.TargetLanguage, "es")
                        ? "en"
                        : "es";

                    if (provider.SupportsLanguagePair(result.DetectedSourceLanguage, correctedTarget))
                    {
                        var flippedRequest = new TranslationRequest(
                            request.Text,
                            result.DetectedSourceLanguage,
                            correctedTarget,
                            IsAutoDetectedDirection: false);

                        using var retryCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                        retryCts.CancelAfter(PerProviderTimeout);

                        result = await provider
                            .TranslateAsync(flippedRequest, config, retryCts.Token)
                            .ConfigureAwait(false);
                    }
                }

                return result with
                {
                    UsedFallback = failureNotes.Count > 0,
                    FailureNotes = failureNotes.Count > 0 ? failureNotes : null
                };
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
                failureNotes.Add($"{provider.DisplayName}: Tiempo de espera agotado.");
            }
            catch (TranslationProviderException ex)
            {
                failureNotes.Add($"{provider.DisplayName}: {ex.Message}");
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

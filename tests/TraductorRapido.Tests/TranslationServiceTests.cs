using System.Net;
using TraductorRapido.Models;
using TraductorRapido.Providers;
using TraductorRapido.Services;
using Xunit;

namespace TraductorRapido.Tests;

public sealed class TranslationServiceTests
{
    [Fact]
    public async Task TranslateAsync_SameExplicitSourceAndTarget_ShortCircuitsLocally()
    {
        int calls = 0;
        var provider = new FakeProvider("google", "Google", requiresKey: false, (_, _, _) =>
        {
            calls++;
            return Task.FromResult(new TranslationResult("ignored", "Google", "es", "es"));
        });

        var service = new TranslationService([provider]);
        TranslationResult result = await service.TranslateAsync(
            new TranslationRequest("  Hola mundo  ", "es", "es", IsAutoDetectedDirection: false),
            ProviderMode.Auto,
            new AppConfig(),
            CancellationToken.None);

        Assert.Equal("Hola mundo", result.TranslatedText);
        Assert.Equal("Local", result.ProviderName);
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task TranslateAsync_AutoMode_FallsBackOn429And456AndUriFormatException_AndDoesNotCacheFallback()
    {
        int googleCalls = 0;
        int myMemoryCalls = 0;
        int lingvaCalls = 0;
        int deepLCalls = 0;

        var google = new FakeProvider("google", "Google", false, (_, _, _) =>
        {
            googleCalls++;
            throw new TranslationProviderException("Google", ProviderFailureKind.RateLimitOrQuota, "429", HttpStatusCode.TooManyRequests);
        });
        var myMemory = new FakeProvider("mymemory", "MyMemory", false, (_, _, _) =>
        {
            myMemoryCalls++;
            throw new UriFormatException("URI too long");
        });
        var lingva = new FakeProvider("lingva", "Lingva", false, (_, _, _) =>
        {
            lingvaCalls++;
            throw new TranslationProviderException("Lingva", ProviderFailureKind.RateLimitOrQuota, "456", (HttpStatusCode)456);
        });
        var deepL = new FakeProvider("deepl", "DeepL", true, (_, _, _) =>
        {
            deepLCalls++;
            return Task.FromResult(new TranslationResult("Hola desde DeepL", "DeepL", "en", "es"));
        });

        var service = new TranslationService([google, myMemory, lingva, deepL]);
        var config = new AppConfig { DeepLApiKey = "test:fx" };
        var request = new TranslationRequest("Hello", "auto", "es");

        TranslationResult r1 = await service.TranslateAsync(request, ProviderMode.Auto, config, CancellationToken.None);
        Assert.Equal("Hola desde DeepL", r1.TranslatedText);
        Assert.True(r1.UsedFallback);
        Assert.NotNull(r1.FailureNotes);
        Assert.Equal(3, r1.FailureNotes!.Count);

        // Los resultados con UsedFallback=true NO deben quedar en caché.
        TranslationResult r2 = await service.TranslateAsync(request, ProviderMode.Auto, config, CancellationToken.None);
        Assert.Equal("Hola desde DeepL", r2.TranslatedText);
        Assert.Equal(2, googleCalls);
        Assert.Equal(2, myMemoryCalls);
        Assert.Equal(2, lingvaCalls);
        Assert.Equal(2, deepLCalls);
    }

    [Fact]
    public async Task TranslateAsync_LruCache_ReturnsCachedResultAndClearCacheEvicts()
    {
        int calls = 0;
        var google = new FakeProvider("google", "Google", false, (req, _, _) =>
        {
            calls++;
            return Task.FromResult(new TranslationResult($"[{calls}] {req.Text}", "Google", "en", "es"));
        });

        var service = new TranslationService([google]);
        var config = new AppConfig();
        var request = new TranslationRequest("Hello cache", "auto", "es");

        TranslationResult first = await service.TranslateAsync(request, ProviderMode.Auto, config, CancellationToken.None);
        TranslationResult second = await service.TranslateAsync(request, ProviderMode.Auto, config, CancellationToken.None);

        Assert.Equal(1, calls);
        Assert.Equal(first.TranslatedText, second.TranslatedText);

        service.ClearCache();

        TranslationResult third = await service.TranslateAsync(request, ProviderMode.Auto, config, CancellationToken.None);
        Assert.Equal(2, calls);
        Assert.Equal("[2] Hello cache", third.TranslatedText);
    }

    [Fact]
    public async Task TranslateAsync_AutoDirectionCollision_UsesPreferredFallbackTargetLanguage()
    {
        var seenTargets = new List<string>();
        var google = new FakeProvider("google", "Google", false, (req, _, _) =>
        {
            seenTargets.Add(req.TargetLanguage);
            if (req.TargetLanguage == "es")
            {
                return Task.FromResult(new TranslationResult(req.Text, "Google", "es", "es"));
            }
            return Task.FromResult(new TranslationResult("Bonjour le monde", "Google", "es", req.TargetLanguage));
        });

        var service = new TranslationService([google]);
        var request = new TranslationRequest(
            "Hola mundo",
            "auto",
            "es",
            IsAutoDetectedDirection: true,
            PreferredFallbackTargetLanguage: "fr");

        TranslationResult result = await service.TranslateAsync(request, ProviderMode.Auto, new AppConfig(), CancellationToken.None);

        Assert.Equal(["es", "fr"], seenTargets);
        Assert.Equal("fr", result.TargetLanguage);
        Assert.Equal("Bonjour le monde", result.TranslatedText);
    }

    [Fact]
    public async Task TranslateAsync_ManualKeyedProviderWithoutKey_ThrowsMissingApiKey()
    {
        var deepL = new FakeProvider("deepl", "DeepL", true, (_, _, _) =>
            Task.FromResult(new TranslationResult("x", "DeepL", "en", "es")));

        var service = new TranslationService([deepL]);

        TranslationProviderException ex = await Assert.ThrowsAsync<TranslationProviderException>(() =>
            service.TranslateAsync(new TranslationRequest("Hello", "en", "es"), ProviderMode.DeepL, new AppConfig(), CancellationToken.None));

        Assert.Equal(ProviderFailureKind.MissingApiKey, ex.Kind);
    }

    private sealed class FakeProvider : ITranslationProvider
    {
        private readonly Func<TranslationRequest, AppConfig, CancellationToken, Task<TranslationResult>> _handler;

        public FakeProvider(
            string id,
            string displayName,
            bool requiresKey,
            Func<TranslationRequest, AppConfig, CancellationToken, Task<TranslationResult>> handler)
        {
            Id = id;
            DisplayName = displayName;
            RequiresApiKey = requiresKey;
            _handler = handler;
        }

        public string Id { get; }
        public string DisplayName { get; }
        public bool RequiresApiKey { get; }

        public bool IsConfigured(AppConfig config)
        {
            if (!RequiresApiKey) return true;
            return Id == "deepl"
                ? !string.IsNullOrWhiteSpace(config.DeepLApiKey)
                : !string.IsNullOrWhiteSpace(config.AzureApiKey);
        }

        public bool SupportsLanguagePair(string sourceLanguage, string targetLanguage) => true;

        public Task<TranslationResult> TranslateAsync(TranslationRequest request, AppConfig config, CancellationToken ct)
            => _handler(request, config, ct);
    }
}

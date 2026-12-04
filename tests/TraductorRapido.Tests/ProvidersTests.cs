using System.Net;
using System.Text;
using TraductorRapido.Models;
using TraductorRapido.Providers;
using Xunit;

namespace TraductorRapido.Tests;

public sealed class ProvidersTests
{
    [Fact]
    public async Task DeepL_FreeKeyEndingWithFx_UsesFreeEndpoint()
    {
        HttpRequestMessage? captured = null;
        using var httpClient = CreateClient(req =>
        {
            captured = req;
            return JsonResponse("""{"translations":[{"detected_source_language":"EN","text":"Hola mundo"}]}""");
        });

        var provider = new DeepLTranslateProvider(httpClient);
        var config = new AppConfig { DeepLApiKey = "abc12345:fx" };

        TranslationResult result = await provider.TranslateAsync(
            new TranslationRequest("Hello world", "auto", "es"),
            config,
            CancellationToken.None);

        Assert.NotNull(captured);
        Assert.Equal("https://api-free.deepl.com/v2/translate", captured!.RequestUri!.ToString());
        Assert.Equal("DeepL-Auth-Key abc12345:fx", captured.Headers.GetValues("Authorization").Single());
        Assert.Equal("Hola mundo", result.TranslatedText);
        Assert.Equal("en", result.DetectedSourceLanguage);
    }

    [Fact]
    public async Task DeepL_ProKeyWithoutFx_UsesProEndpoint()
    {
        HttpRequestMessage? captured = null;
        using var httpClient = CreateClient(req =>
        {
            captured = req;
            return JsonResponse("""{"translations":[{"detected_source_language":"ES","text":"Hello world"}]}""");
        });

        var provider = new DeepLTranslateProvider(httpClient);
        var config = new AppConfig { DeepLApiKey = "pro-key-99999" };

        TranslationResult result = await provider.TranslateAsync(
            new TranslationRequest("Hola mundo", "auto", "en"),
            config,
            CancellationToken.None);

        Assert.NotNull(captured);
        Assert.Equal("https://api.deepl.com/v2/translate", captured!.RequestUri!.ToString());
        Assert.Equal("Hello world", result.TranslatedText);
        Assert.Equal("es", result.DetectedSourceLanguage);
    }

    [Fact]
    public async Task Lingva_EncodesSlashesAsFullWidthAndRestoresThemAndParsesDetectedSource()
    {
        string? capturedUrl = null;
        using var httpClient = CreateClient(req =>
        {
            capturedUrl = req.RequestUri!.AbsoluteUri;
            return JsonResponse("""{"translation":"Fecha 2026\uFF0F12\uFF0F04 en https:\uFF0F\uFF0Fexample.com","info":{"detectedSource":"en"}}""");
        });

        var provider = new LingvaTranslateProvider(httpClient);
        TranslationResult result = await provider.TranslateAsync(
            new TranslationRequest("Date 2026/12/04 at https://example.com", "auto", "es"),
            new AppConfig(),
            CancellationToken.None);

        Assert.NotNull(capturedUrl);
        Assert.DoesNotContain("%2F", capturedUrl!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(Uri.EscapeDataString("\uFF0F"), capturedUrl!, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("Fecha 2026/12/04 en https://example.com", result.TranslatedText);
        Assert.Equal("en", result.DetectedSourceLanguage);
    }

    [Fact]
    public async Task Google_ShortTextUsesGet_LongTextUsesPostFormUrlEncoded()
    {
        var methods = new List<HttpMethod>();
        string? postBody = null;

        using var httpClient = CreateClient(req =>
        {
            methods.Add(req.Method);
            if (req.Method == HttpMethod.Post && req.Content is not null)
            {
                postBody = req.Content.ReadAsStringAsync().GetAwaiter().GetResult();
            }
            return JsonResponse("""[[["Traducido","Original",null,null,1]],null,"en"]""");
        });

        var provider = new GoogleTranslateProvider(httpClient);
        var config = new AppConfig();

        await provider.TranslateAsync(new TranslationRequest("Short text", "auto", "es"), config, CancellationToken.None);

        string longText = new string('a', 1300);
        await provider.TranslateAsync(new TranslationRequest(longText, "auto", "es"), config, CancellationToken.None);

        Assert.Equal([HttpMethod.Get, HttpMethod.Post], methods);
        Assert.NotNull(postBody);
        Assert.StartsWith("q=", postBody!, StringComparison.Ordinal);
        Assert.Contains(longText, postBody!);
    }

    [Fact]
    public async Task MyMemory_TextOver500Bytes_ThrowsImmediatelyWithoutHttpCall()
    {
        int calls = 0;
        using var httpClient = CreateClient(_ =>
        {
            calls++;
            return JsonResponse("""{"responseStatus":200,"responseData":{"translatedText":"ok"}}""");
        });

        var provider = new MyMemoryTranslateProvider(httpClient);
        string bigText = new string('ñ', 260); // 520 bytes UTF-8

        TranslationProviderException ex = await Assert.ThrowsAsync<TranslationProviderException>(() =>
            provider.TranslateAsync(new TranslationRequest(bigText, "es", "en"), new AppConfig(), CancellationToken.None));

        Assert.Equal(ProviderFailureKind.RateLimitOrQuota, ex.Kind);
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task Azure_Http403_ClassifiedAsAuthenticationError()
    {
        string? capturedUrl = null;
        using var httpClient = CreateClient(req =>
        {
            capturedUrl = req.RequestUri!.ToString();
            return new HttpResponseMessage(HttpStatusCode.Forbidden)
            {
                Content = new StringContent("""{"error":{"code":403000,"message":"Forbidden"}}""", Encoding.UTF8, "application/json")
            };
        });

        var provider = new AzureTranslateProvider(httpClient);
        var config = new AppConfig { AzureApiKey = "bad-key", AzureRegion = "eastus" };

        TranslationProviderException ex = await Assert.ThrowsAsync<TranslationProviderException>(() =>
            provider.TranslateAsync(new TranslationRequest("Hello", "ny", "hmn"), config, CancellationToken.None));

        Assert.Equal(ProviderFailureKind.AuthenticationError, ex.Kind);
        Assert.Equal(HttpStatusCode.Forbidden, ex.StatusCode);
        Assert.Contains("to=mww", capturedUrl!);
        Assert.Contains("from=nya", capturedUrl!);
    }

    private static HttpClient CreateClient(Func<HttpRequestMessage, HttpResponseMessage> responder)
    {
        return new HttpClient(new StubHttpMessageHandler(responder));
    }

    private static HttpResponseMessage JsonResponse(string json)
    {
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return Task.FromResult(_responder(request));
        }
    }
}

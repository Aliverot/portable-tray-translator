using System.Net;
using TraductorRapido.Models;

namespace TraductorRapido.Providers;

internal static class ProviderHttpHelper
{
    public static async Task<string> SendAndReadStringAsync(
        HttpClient httpClient,
        HttpRequestMessage request,
        string providerName,
        bool treat403AsAuthError,
        CancellationToken ct)
    {
        HttpResponseMessage response;
        try
        {
            response = await httpClient.SendAsync(request, ct).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (HttpRequestException ex)
        {
            throw new TranslationProviderException(
                providerName,
                ProviderFailureKind.NetworkOrTimeout,
                $"Error de red: {ex.Message}",
                ex.StatusCode,
                ex);
        }
        catch (TaskCanceledException ex)
        {
            throw new TranslationProviderException(
                providerName,
                ProviderFailureKind.NetworkOrTimeout,
                "Tiempo de espera agotado.",
                null,
                ex);
        }

        using (response)
        {
            string body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw CreateHttpException(providerName, response.StatusCode, body, treat403AsAuthError);
            }

            return body;
        }
    }

    public static TranslationProviderException CreateHttpException(
        string providerName,
        HttpStatusCode statusCode,
        string? body,
        bool treat403AsAuthError)
    {
        int code = (int)statusCode;
        ProviderFailureKind kind;
        string reason;

        if (code == 429 || code == 456)
        {
            kind = ProviderFailureKind.RateLimitOrQuota;
            reason = code == 456
                ? "Límite de cuota alcanzado (HTTP 456)."
                : "Demasiadas peticiones (HTTP 429).";
        }
        else if (code == 401)
        {
            kind = ProviderFailureKind.AuthenticationError;
            reason = "API key inválida o sin permisos (HTTP 401).";
        }
        else if (code == 403 && treat403AsAuthError)
        {
            kind = ProviderFailureKind.AuthenticationError;
            reason = "API key/región inválida, sin permisos o cuota agotada (HTTP 403).";
        }
        else if (code == 403)
        {
            kind = ProviderFailureKind.RateLimitOrQuota;
            reason = "Acceso bloqueado o límite alcanzado (HTTP 403).";
        }
        else if (code >= 500)
        {
            kind = ProviderFailureKind.ServerError;
            reason = $"Error del servidor (HTTP {code}).";
        }
        else
        {
            kind = ProviderFailureKind.InvalidResponse;
            reason = $"HTTP {code}";
        }

        if (!string.IsNullOrWhiteSpace(body) && body.Length <= 180)
        {
            reason = $"{reason} {body.Trim()}";
        }

        return new TranslationProviderException(providerName, kind, reason, statusCode);
    }

    public static string NormalizeLanguageCode(string? raw, string fallback)
    {
        return LanguageCatalog.NormalizeDetectedCode(raw, fallback);
    }
}

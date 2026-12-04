using System.Net;

namespace TraductorRapido.Models;

public sealed record TranslationRequest(
    string Text,
    string SourceLanguage,
    string TargetLanguage,
    bool IsAutoDetectedDirection = true,
    string? PreferredFallbackTargetLanguage = null);

public sealed record TranslationResult(
    string TranslatedText,
    string ProviderName,
    string DetectedSourceLanguage,
    string TargetLanguage,
    bool UsedFallback = false,
    IReadOnlyList<string>? FailureNotes = null);

public enum ProviderFailureKind
{
    MissingApiKey,
    UnsupportedLanguage,
    RateLimitOrQuota,
    AuthenticationError,
    NetworkOrTimeout,
    ServerError,
    InvalidResponse
}

public sealed class TranslationProviderException : Exception
{
    public string ProviderName { get; }
    public ProviderFailureKind Kind { get; }
    public HttpStatusCode? StatusCode { get; }

    public TranslationProviderException(
        string providerName,
        ProviderFailureKind kind,
        string message,
        HttpStatusCode? statusCode = null,
        Exception? innerException = null)
        : base(message, innerException)
    {
        ProviderName = providerName;
        Kind = kind;
        StatusCode = statusCode;
    }
}

public sealed class TranslationFailedException : Exception
{
    public IReadOnlyList<string> AttemptErrors { get; }

    public TranslationFailedException(IReadOnlyList<string> attemptErrors)
        : base(attemptErrors.Count > 0
            ? string.Join(" | ", attemptErrors)
            : "No se pudo completar la traducción con ningún motor.")
    {
        AttemptErrors = attemptErrors;
    }
}

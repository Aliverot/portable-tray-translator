using TraductorRapido.Services;
using Xunit;

namespace TraductorRapido.Tests;

public sealed class LanguageDetectorTests
{
    [Theory]
    [InlineData("Überraschung", "de")]
    [InlineData("Die Straße in München ist sehr groß für alle Bücher", "de")]
    [InlineData("Hallo, wie geht es dir heute?", "de")]
    [InlineData("C'est un été très chaud et j'aime cette œuvre", "fr")]
    [InlineData("Bonjour, comment ça va? Merci beaucoup pour votre aide", "fr")]
    [InlineData("Não está funcionando também, obrigado pela atenção", "pt")]
    [InlineData("Olá, você está bem? Muito obrigado por tudo", "pt")]
    [InlineData("Buongiorno, perché questo caffè è molto buono?", "it")]
    [InlineData("Però tutto questo è ancora qui, grazie mille", "it")]
    [InlineData("Hola, ¿cómo estás? El niño también guardó el archivo", "es")]
    [InlineData("I don't think this window should close right now", "en")]
    [InlineData("The application translates the selected text quickly", "en")]
    public void DetectLanguage_LatinLanguages_ReturnsExpectedCode(string text, string expected)
    {
        string? detected = LanguageDetector.DetectLanguage(text);
        Assert.Equal(expected, detected);
    }

    [Theory]
    [InlineData("こんにちは世界", "ja")]
    [InlineData("안녕하세요 세계", "ko")]
    [InlineData("你好世界今天天气很好", "zh-CN")]
    [InlineData("Привет, как дела?", "ru")]
    [InlineData("Привіт, як справи? Київ", "uk")]
    [InlineData("مرحبا بالعالم", "ar")]
    [InlineData("שלום עולם", "he")]
    [InlineData("Γειά σου κόσμε", "el")]
    [InlineData("สวัสดีชาวโลก", "th")]
    [InlineData("नमस्ते दुनिया", "hi")]
    public void DetectLanguage_NonLatinScripts_ReturnsExpectedCode(string text, string expected)
    {
        string? detected = LanguageDetector.DetectLanguage(text);
        Assert.Equal(expected, detected);
    }

    [Fact]
    public void DetectLanguage_MixedScriptWithIsolatedForeignQuote_DoesNotMisclassifyAsForeignScript()
    {
        string spanishWithKanji = "La palabra 東京 significa Tokio en español y aparece en este párrafo completo para explicar el ejemplo.";
        string englishWithCyrillic = "The word привет means hello in Russian and this entire sentence is clearly written in English.";

        Assert.Equal("es", LanguageDetector.DetectLanguage(spanishWithKanji));
        Assert.Equal("en", LanguageDetector.DetectLanguage(englishWithCyrillic));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("12345")]
    [InlineData("ok")]
    public void DetectLanguage_AmbiguousOrEmpty_ReturnsNull(string text)
    {
        Assert.Null(LanguageDetector.DetectLanguage(text));
    }
}

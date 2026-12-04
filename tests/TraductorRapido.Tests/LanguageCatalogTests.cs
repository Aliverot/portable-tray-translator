using TraductorRapido.Models;
using Xunit;

namespace TraductorRapido.Tests;

public sealed class LanguageCatalogTests
{
    [Theory]
    [InlineData("ny", "nya")]
    [InlineData("hmn", "mww")]
    [InlineData("zh-CN", "zh-Hans")]
    [InlineData("zh-TW", "zh-Hant")]
    [InlineData("tl", "fil")]
    [InlineData("no", "nb")]
    [InlineData("sr", "sr-Latn")]
    public void ToAzureCode_MapsSpecialCodesCorrectly(string canonical, string expectedAzure)
    {
        Assert.Equal(expectedAzure, LanguageCatalog.ToAzureCode(canonical));
    }

    [Theory]
    [InlineData("nya", "ny")]
    [InlineData("mww", "hmn")]
    [InlineData("zh-Hans", "zh-CN")]
    [InlineData("zh-Hant", "zh-TW")]
    [InlineData("fil", "tl")]
    [InlineData("nb", "no")]
    [InlineData("iw", "he")]
    [InlineData("jw", "jv")]
    public void NormalizeDetectedCode_MapsProviderCodesBackToCanonical(string raw, string expected)
    {
        Assert.Equal(expected, LanguageCatalog.NormalizeDetectedCode(raw, "en"));
    }

    [Fact]
    public void GetLanguagesForMode_FiltersDeepLSubsetCorrectly()
    {
        IReadOnlyList<LanguageOption> googleTargets = LanguageCatalog.GetLanguagesForMode(ProviderMode.Google, includeAuto: false);
        IReadOnlyList<LanguageOption> deepLTargets = LanguageCatalog.GetLanguagesForMode(ProviderMode.DeepL, includeAuto: false);
        IReadOnlyList<LanguageOption> deepLSources = LanguageCatalog.GetLanguagesForMode(ProviderMode.DeepL, includeAuto: true);

        Assert.True(googleTargets.Count > 90);
        Assert.True(deepLTargets.Count < googleTargets.Count);
        Assert.Equal(LanguageCatalog.AutoCode, deepLSources[0].Code);
        Assert.DoesNotContain(deepLTargets, l => l.Code == "hi");
        Assert.Contains(deepLTargets, l => l.Code == "es");
        Assert.Contains(deepLTargets, l => l.Code == "pt-PT");
    }

    [Fact]
    public void ProviderModeHelper_IndexOf_MatchesAllModes()
    {
        for (int i = 0; i < ProviderModeHelper.AllModes.Count; i++)
        {
            Assert.Equal(i, ProviderModeHelper.IndexOf(ProviderModeHelper.AllModes[i]));
        }
    }
}

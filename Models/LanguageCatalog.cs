namespace TraductorRapido.Models;

[Flags]
public enum ProviderSupport
{
    None = 0,
    Google = 1 << 0,
    MyMemory = 1 << 1,
    Lingva = 1 << 2,
    DeepL = 1 << 3,
    Azure = 1 << 4,
    All = Google | MyMemory | Lingva | DeepL | Azure,
    AllExceptDeepL = Google | MyMemory | Lingva | Azure
}

public sealed record LanguageOption(
    string Code,
    string DisplayName,
    string ShortTag,
    ProviderSupport SupportedBy)
{
    public override string ToString() => DisplayName;
}

/// <summary>
/// Catálogo completo de idiomas soportados por los 5 motores y mapeo de códigos por API.
/// </summary>
public static class LanguageCatalog
{
    public const string AutoCode = "auto";

    public static LanguageOption AutoOption { get; } =
        new(AutoCode, "Auto (Detectar)", "AUTO", ProviderSupport.All);

    public static IReadOnlyList<LanguageOption> AllLanguages { get; } = BuildCatalog();

    private static readonly Dictionary<string, LanguageOption> ByCode =
        AllLanguages.ToDictionary(l => l.Code, StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<LanguageOption> GetLanguagesForMode(ProviderMode mode, bool includeAuto)
    {
        ProviderSupport required = ToSupportFlag(mode);
        var list = new List<LanguageOption>(AllLanguages.Count + 1);
        if (includeAuto)
        {
            list.Add(AutoOption);
        }

        foreach (LanguageOption lang in AllLanguages)
        {
            if (required == ProviderSupport.None || (lang.SupportedBy & required) == required)
            {
                list.Add(lang);
            }
        }

        return list;
    }

    public static ProviderSupport ToSupportFlag(ProviderMode mode)
    {
        return mode switch
        {
            ProviderMode.Google => ProviderSupport.Google,
            ProviderMode.MyMemory => ProviderSupport.MyMemory,
            ProviderMode.Lingva => ProviderSupport.Lingva,
            ProviderMode.DeepL => ProviderSupport.DeepL,
            ProviderMode.Azure => ProviderSupport.Azure,
            _ => ProviderSupport.None
        };
    }

    public static LanguageOption? FindByCode(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return null;
        }

        string trimmed = code.Trim();
        if (string.Equals(trimmed, AutoCode, StringComparison.OrdinalIgnoreCase))
        {
            return AutoOption;
        }

        return ByCode.TryGetValue(trimmed, out LanguageOption? found) ? found : null;
    }

    public static string GetShortTag(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return "AUTO";
        }

        LanguageOption? option = FindByCode(code);
        return option is not null ? option.ShortTag : code.Trim().ToUpperInvariant();
    }

    public static bool IsSupportedBy(string? code, ProviderSupport provider, bool allowAuto = false)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return allowAuto;
        }

        if (string.Equals(code.Trim(), AutoCode, StringComparison.OrdinalIgnoreCase))
        {
            return allowAuto;
        }

        LanguageOption? option = FindByCode(code);
        return option is not null && (option.SupportedBy & provider) == provider;
    }

    public static bool AreSameBaseLanguage(string? codeA, string? codeB)
    {
        string baseA = GetBaseLanguage(codeA);
        string baseB = GetBaseLanguage(codeB);
        return !string.IsNullOrEmpty(baseA) &&
               string.Equals(baseA, baseB, StringComparison.OrdinalIgnoreCase);
    }

    public static string GetBaseLanguage(string? code)
    {
        if (string.IsNullOrWhiteSpace(code))
        {
            return string.Empty;
        }

        string normalized = NormalizeDetectedCode(code, code.Trim().ToLowerInvariant());
        int dash = normalized.IndexOf('-');
        return dash > 0 ? normalized[..dash] : normalized;
    }

    public static string ToGoogleCode(string canonical)
    {
        if (string.IsNullOrWhiteSpace(canonical) ||
            string.Equals(canonical, AutoCode, StringComparison.OrdinalIgnoreCase))
        {
            return "auto";
        }

        return canonical.Trim().ToLowerInvariant() switch
        {
            "pt-pt" => "pt",
            "en-gb" => "en",
            "es-419" => "es",
            "fr-ca" => "fr",
            "jv" => "jw",
            "zh-cn" => "zh-CN",
            "zh-tw" => "zh-TW",
            var other => other
        };
    }

    public static string ToLingvaCode(string canonical)
    {
        if (string.IsNullOrWhiteSpace(canonical) ||
            string.Equals(canonical, AutoCode, StringComparison.OrdinalIgnoreCase))
        {
            return "auto";
        }

        return canonical.Trim().ToLowerInvariant() switch
        {
            "zh-cn" => "zh",
            "zh-tw" => "zh_HANT",
            "pt-pt" => "pt",
            "en-gb" => "en",
            "es-419" => "es",
            "fr-ca" => "fr",
            var other => other
        };
    }

    public static string ToMyMemoryCode(string canonical)
    {
        if (string.IsNullOrWhiteSpace(canonical))
        {
            return "en";
        }

        return canonical.Trim().ToLowerInvariant() switch
        {
            "pt" => "pt-BR",
            "pt-pt" => "pt-PT",
            "zh-cn" => "zh-CN",
            "zh-tw" => "zh-TW",
            "en-gb" => "en-GB",
            "es-419" => "es-MX",
            "fr-ca" => "fr-CA",
            var other => other
        };
    }

    public static string? ToDeepLSourceCode(string canonical)
    {
        if (string.IsNullOrWhiteSpace(canonical) ||
            string.Equals(canonical, AutoCode, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (!IsSupportedBy(canonical, ProviderSupport.DeepL))
        {
            return null;
        }

        return canonical.Trim().ToLowerInvariant() switch
        {
            "en" or "en-gb" => "EN",
            "es" or "es-419" => "ES",
            "pt" or "pt-pt" => "PT",
            "fr" or "fr-ca" => "FR",
            "zh-cn" or "zh-tw" => "ZH",
            "no" => "NB",
            var other => other.ToUpperInvariant()
        };
    }

    public static string? ToDeepLTargetCode(string canonical)
    {
        if (!IsSupportedBy(canonical, ProviderSupport.DeepL))
        {
            return null;
        }

        return canonical.Trim().ToLowerInvariant() switch
        {
            "en" => "EN-US",
            "en-gb" => "EN-GB",
            "es" => "ES",
            "es-419" => "ES-419",
            "pt" => "PT-BR",
            "pt-pt" => "PT-PT",
            "fr" => "FR",
            "fr-ca" => "FR-CA",
            "zh-cn" => "ZH-HANS",
            "zh-tw" => "ZH-HANT",
            "no" => "NB",
            var other => other.ToUpperInvariant()
        };
    }

    public static string? ToAzureCode(string canonical)
    {
        if (string.IsNullOrWhiteSpace(canonical) ||
            string.Equals(canonical, AutoCode, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (!IsSupportedBy(canonical, ProviderSupport.Azure))
        {
            return null;
        }

        return canonical.Trim().ToLowerInvariant() switch
        {
            "zh-cn" => "zh-Hans",
            "zh-tw" => "zh-Hant",
            "no" => "nb",
            "tl" => "fil",
            "pt-pt" => "pt-pt",
            "en-gb" => "en",
            "es-419" => "es",
            "fr-ca" => "fr-ca",
            "sr" => "sr-Latn",
            "ny" => "nya",
            "hmn" => "mww",
            var other => other
        };
    }

    public static string NormalizeDetectedCode(string? raw, string fallback)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return fallback;
        }

        string normalized = raw.Trim().Replace('_', '-');
        string lower = normalized.ToLowerInvariant();

        switch (lower)
        {
            case "zh":
            case "zh-cn":
            case "zh-hans":
                return "zh-CN";
            case "zh-tw":
            case "zh-hant":
                return "zh-TW";
            case "nb":
            case "nn":
                return "no";
            case "fil":
                return "tl";
            case "iw":
                return "he";
            case "jw":
                return "jv";
            case "pt-pt":
                return "pt-PT";
            case "pt-br":
                return "pt";
            case "en-us":
                return "en";
            case "en-gb":
                return "en-GB";
            case "es-419":
                return "es-419";
            case "fr-ca":
                return "fr-CA";
            case "nya":
                return "ny";
            case "mww":
                return "hmn";
        }

        if (ByCode.TryGetValue(lower, out LanguageOption? exact))
        {
            return exact.Code;
        }

        int dash = lower.IndexOf('-');
        if (dash > 0)
        {
            string baseCode = lower[..dash];
            if (ByCode.TryGetValue(baseCode, out LanguageOption? baseMatch))
            {
                return baseMatch.Code;
            }
            return baseCode;
        }

        return lower;
    }

    private static IReadOnlyList<LanguageOption> BuildCatalog()
    {
        // Idiomas principales arriba para acceso rápido, seguidos del catálogo completo alfabético.
        LanguageOption[] common =
        [
            new("es", "Español", "ES", ProviderSupport.All),
            new("en", "Inglés", "EN", ProviderSupport.All),
            new("fr", "Francés", "FR", ProviderSupport.All),
            new("de", "Alemán", "DE", ProviderSupport.All),
            new("pt", "Portugués (Brasil)", "PT", ProviderSupport.All),
            new("pt-PT", "Portugués (Portugal)", "PT-PT", ProviderSupport.All),
            new("it", "Italiano", "IT", ProviderSupport.All),
            new("ja", "Japonés", "JA", ProviderSupport.All),
            new("ko", "Coreano", "KO", ProviderSupport.All),
            new("zh-CN", "Chino (Simplificado)", "ZH-CN", ProviderSupport.All),
            new("zh-TW", "Chino (Tradicional)", "ZH-TW", ProviderSupport.All),
            new("ru", "Ruso", "RU", ProviderSupport.All),
            new("ar", "Árabe", "AR", ProviderSupport.All)
        ];

        LanguageOption[] extended =
        [
            new("af", "Afrikáans", "AF", ProviderSupport.AllExceptDeepL),
            new("sq", "Albanés", "SQ", ProviderSupport.AllExceptDeepL),
            new("am", "Amhárico", "AM", ProviderSupport.AllExceptDeepL),
            new("hy", "Armenio", "HY", ProviderSupport.AllExceptDeepL),
            new("as", "Asamés", "AS", ProviderSupport.AllExceptDeepL),
            new("az", "Azerbaiyano", "AZ", ProviderSupport.AllExceptDeepL),
            new("bn", "Bengalí", "BN", ProviderSupport.AllExceptDeepL),
            new("be", "Bielorruso", "BE", ProviderSupport.Google | ProviderSupport.MyMemory | ProviderSupport.Lingva),
            new("my", "Birmano", "MY", ProviderSupport.AllExceptDeepL),
            new("bs", "Bosnio", "BS", ProviderSupport.AllExceptDeepL),
            new("bg", "Búlgaro", "BG", ProviderSupport.All),
            new("kn", "Canarés", "KN", ProviderSupport.AllExceptDeepL),
            new("ca", "Catalán", "CA", ProviderSupport.AllExceptDeepL),
            new("ceb", "Cebuano", "CEB", ProviderSupport.Google | ProviderSupport.MyMemory | ProviderSupport.Lingva),
            new("cs", "Checo", "CS", ProviderSupport.All),
            new("ny", "Chichewa", "NY", ProviderSupport.AllExceptDeepL),
            new("yue", "Chino (Cantonés)", "YUE", ProviderSupport.Google | ProviderSupport.MyMemory | ProviderSupport.Azure),
            new("si", "Cingalés", "SI", ProviderSupport.AllExceptDeepL),
            new("co", "Corso", "CO", ProviderSupport.Google | ProviderSupport.MyMemory | ProviderSupport.Lingva),
            new("ht", "Criollo haitiano", "HT", ProviderSupport.AllExceptDeepL),
            new("hr", "Croata", "HR", ProviderSupport.AllExceptDeepL),
            new("da", "Danés", "DA", ProviderSupport.All),
            new("sk", "Eslovaco", "SK", ProviderSupport.All),
            new("sl", "Esloveno", "SL", ProviderSupport.All),
            new("es-419", "Español (Latinoamérica)", "ES-LA", ProviderSupport.All),
            new("eo", "Esperanto", "EO", ProviderSupport.Google | ProviderSupport.MyMemory | ProviderSupport.Lingva),
            new("et", "Estonio", "ET", ProviderSupport.All),
            new("eu", "Euskera", "EU", ProviderSupport.AllExceptDeepL),
            new("tl", "Filipino (Tagalo)", "TL", ProviderSupport.AllExceptDeepL),
            new("fi", "Finés", "FI", ProviderSupport.All),
            new("fr-CA", "Francés (Canadá)", "FR-CA", ProviderSupport.All),
            new("fy", "Frisón", "FY", ProviderSupport.Google | ProviderSupport.MyMemory | ProviderSupport.Lingva),
            new("gd", "Gaélico escocés", "GD", ProviderSupport.Google | ProviderSupport.MyMemory | ProviderSupport.Lingva),
            new("cy", "Galés", "CY", ProviderSupport.AllExceptDeepL),
            new("gl", "Gallego", "GL", ProviderSupport.AllExceptDeepL),
            new("ka", "Georgiano", "KA", ProviderSupport.AllExceptDeepL),
            new("el", "Griego", "EL", ProviderSupport.All),
            new("gu", "Guyaratí", "GU", ProviderSupport.AllExceptDeepL),
            new("ha", "Hausa", "HA", ProviderSupport.AllExceptDeepL),
            new("haw", "Hawaiano", "HAW", ProviderSupport.Google | ProviderSupport.MyMemory | ProviderSupport.Lingva),
            new("he", "Hebreo", "HE", ProviderSupport.All),
            new("hi", "Hindi", "HI", ProviderSupport.AllExceptDeepL),
            new("hmn", "Hmong", "HMN", ProviderSupport.AllExceptDeepL),
            new("hu", "Húngaro", "HU", ProviderSupport.All),
            new("ig", "Igbo", "IG", ProviderSupport.AllExceptDeepL),
            new("id", "Indonesio", "ID", ProviderSupport.All),
            new("en-GB", "Inglés (Reino Unido)", "EN-GB", ProviderSupport.All),
            new("ga", "Irlandés", "GA", ProviderSupport.AllExceptDeepL),
            new("is", "Islandés", "IS", ProviderSupport.AllExceptDeepL),
            new("jv", "Javanés", "JV", ProviderSupport.Google | ProviderSupport.MyMemory | ProviderSupport.Lingva),
            new("km", "Jemer", "KM", ProviderSupport.AllExceptDeepL),
            new("kk", "Kazajo", "KK", ProviderSupport.AllExceptDeepL),
            new("rw", "Kinyarwanda", "RW", ProviderSupport.AllExceptDeepL),
            new("ky", "Kirguís", "KY", ProviderSupport.AllExceptDeepL),
            new("ku", "Kurdo", "KU", ProviderSupport.AllExceptDeepL),
            new("lo", "Lao", "LO", ProviderSupport.AllExceptDeepL),
            new("la", "Latín", "LA", ProviderSupport.Google | ProviderSupport.MyMemory | ProviderSupport.Lingva),
            new("lv", "Letón", "LV", ProviderSupport.All),
            new("lt", "Lituano", "LT", ProviderSupport.All),
            new("lb", "Luxemburgués", "LB", ProviderSupport.Google | ProviderSupport.MyMemory | ProviderSupport.Lingva),
            new("mk", "Macedonio", "MK", ProviderSupport.AllExceptDeepL),
            new("ml", "Malabar", "ML", ProviderSupport.AllExceptDeepL),
            new("ms", "Malayo", "MS", ProviderSupport.AllExceptDeepL),
            new("mg", "Malgache", "MG", ProviderSupport.AllExceptDeepL),
            new("mt", "Maltés", "MT", ProviderSupport.AllExceptDeepL),
            new("mi", "Maorí", "MI", ProviderSupport.AllExceptDeepL),
            new("mr", "Maratí", "MR", ProviderSupport.AllExceptDeepL),
            new("mn", "Mongol", "MN", ProviderSupport.AllExceptDeepL),
            new("nl", "Neerlandés", "NL", ProviderSupport.All),
            new("ne", "Nepalí", "NE", ProviderSupport.AllExceptDeepL),
            new("no", "Noruego", "NO", ProviderSupport.All),
            new("or", "Oriya", "OR", ProviderSupport.AllExceptDeepL),
            new("pa", "Panyabí", "PA", ProviderSupport.AllExceptDeepL),
            new("ps", "Pastún", "PS", ProviderSupport.AllExceptDeepL),
            new("fa", "Persa", "FA", ProviderSupport.AllExceptDeepL),
            new("pl", "Polaco", "PL", ProviderSupport.All),
            new("qu", "Quechua", "QU", ProviderSupport.AllExceptDeepL),
            new("ro", "Rumano", "RO", ProviderSupport.All),
            new("sm", "Samoano", "SM", ProviderSupport.AllExceptDeepL),
            new("sr", "Serbio", "SR", ProviderSupport.AllExceptDeepL),
            new("st", "Sesoto", "ST", ProviderSupport.AllExceptDeepL),
            new("sn", "Shona", "SN", ProviderSupport.AllExceptDeepL),
            new("sd", "Sindhi", "SD", ProviderSupport.AllExceptDeepL),
            new("so", "Somalí", "SO", ProviderSupport.AllExceptDeepL),
            new("su", "Sondanés", "SU", ProviderSupport.Google | ProviderSupport.MyMemory | ProviderSupport.Lingva),
            new("sw", "Suajili", "SW", ProviderSupport.AllExceptDeepL),
            new("sv", "Sueco", "SV", ProviderSupport.All),
            new("th", "Tailandés", "TH", ProviderSupport.All),
            new("ta", "Tamil", "TA", ProviderSupport.AllExceptDeepL),
            new("tt", "Tártaro", "TT", ProviderSupport.AllExceptDeepL),
            new("tg", "Tayiko", "TG", ProviderSupport.Google | ProviderSupport.MyMemory | ProviderSupport.Lingva),
            new("te", "Telugu", "TE", ProviderSupport.AllExceptDeepL),
            new("tk", "Turcomano", "TK", ProviderSupport.AllExceptDeepL),
            new("tr", "Turco", "TR", ProviderSupport.All),
            new("uk", "Ucraniano", "UK", ProviderSupport.All),
            new("ug", "Uigur", "UG", ProviderSupport.AllExceptDeepL),
            new("ur", "Urdu", "UR", ProviderSupport.AllExceptDeepL),
            new("uz", "Uzbeko", "UZ", ProviderSupport.AllExceptDeepL),
            new("vi", "Vietnamita", "VI", ProviderSupport.All),
            new("xh", "Xhosa", "XH", ProviderSupport.AllExceptDeepL),
            new("yi", "Yidis", "YI", ProviderSupport.Google | ProviderSupport.MyMemory | ProviderSupport.Lingva),
            new("yo", "Yoruba", "YO", ProviderSupport.AllExceptDeepL),
            new("zu", "Zulú", "ZU", ProviderSupport.AllExceptDeepL)
        ];

        var combined = new List<LanguageOption>(common.Length + extended.Length);
        combined.AddRange(common);
        combined.AddRange(extended);
        return combined;
    }
}

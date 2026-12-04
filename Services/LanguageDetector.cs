using System.Text.RegularExpressions;
using TraductorRapido.Models;

namespace TraductorRapido.Services;

/// <summary>
/// Detector heurístico rápido multi-idioma (escritura Unicode + pistas latinas) sin dependencias externas.
/// </summary>
public static partial class LanguageDetector
{
    private static readonly HashSet<string> SpanishStopwords = new(StringComparer.OrdinalIgnoreCase)
    {
        "el", "la", "los", "las", "un", "una", "unos", "unas", "de", "del", "al",
        "y", "o", "pero", "sino", "porque", "aunque", "como", "cuando", "donde",
        "quien", "que", "cual", "cuyo", "este", "esta", "estos", "estas", "ese",
        "esa", "esos", "esas", "aquel", "aquella", "yo", "tu", "usted", "ustedes",
        "nosotros", "nosotras", "ellos", "ellas", "su", "sus", "nuestro", "nuestra",
        "nuestros", "nuestras", "mi", "mis", "tus", "para", "por", "con",
        "entre", "sobre", "hacia", "desde", "hasta", "contra", "durante", "mediante",
        "segun", "ante", "bajo", "tras", "muy", "mas", "menos", "tambien", "tampoco",
        "siempre", "nunca", "aqui", "alli", "ahora", "despues", "antes", "luego",
        "entonces", "hola", "gracias", "buenos", "buenas", "dias", "tardes", "noches",
        "favor", "es", "son", "estan", "fue", "fueron", "era", "eran",
        "ser", "estar", "haber", "tener", "hacer", "poder", "decir", "ir", "ver",
        "dar", "saber", "querer", "llegar", "pasar", "deber", "poner", "parecer",
        "quedar", "creer", "hablar", "llevar", "dejar", "seguir", "encontrar", "llamar",
        "hay", "habia", "hubo", "todo", "toda", "todos", "todas", "nada", "algo",
        "alguien", "nadie", "otro", "otra", "otros", "otras", "mismo", "misma",
        "cada", "solo", "solamente", "ademas", "todavia", "aun", "ya", "si", "quizas",
        "claro", "bueno", "bien", "mal", "mejor", "peor", "grande", "pequeno",
        "nuevo", "nueva", "viejo", "vieja", "primer", "primera", "ultimo", "ultima",
        "archivo", "ventana", "teclado", "pantalla", "aplicacion", "usuario", "clave",
        "contrasena", "guardar", "cerrar", "copiar", "traducir", "idioma", "espanol", "ingles"
    };

    private static readonly HashSet<string> EnglishStopwords = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "an", "and", "or", "but", "because", "although", "though", "while",
        "when", "where", "who", "whom", "whose", "which", "that", "this", "these",
        "those", "what", "why", "how", "i", "you", "she", "it", "we", "they", "him",
        "her", "us", "them", "my", "your", "his", "its", "our", "their", "mine",
        "yours", "ours", "theirs", "is", "are", "was", "were", "be", "been", "being",
        "am", "have", "has", "had", "having", "do", "does", "did", "doing", "done",
        "will", "would", "shall", "should", "can", "could", "may", "might", "must",
        "of", "to", "in", "on", "at", "by", "for", "with", "from", "into", "onto",
        "upon", "about", "above", "below", "under", "over", "between", "among",
        "through", "during", "before", "after", "since", "until", "without", "within",
        "against", "towards", "very", "more", "most", "less", "least", "also", "too",
        "either", "neither", "always", "never", "here", "there", "now", "then",
        "today", "tomorrow", "yesterday", "hello", "thanks", "thank", "please", "good",
        "morning", "afternoon", "evening", "night", "yes", "not", "all", "some",
        "any", "none", "nothing", "something", "someone", "anyone", "nobody", "every",
        "each", "other", "another", "same", "only", "just", "still", "yet", "already",
        "maybe", "perhaps", "make", "get", "go", "know", "take", "see", "think",
        "look", "want", "give", "use", "find", "tell", "ask", "work", "seem", "feel",
        "try", "leave", "call", "need", "become", "keep", "let", "begin", "help",
        "show", "hear", "play", "run", "move", "live", "believe", "bring", "happen",
        "write", "provide", "sit", "stand", "lose", "pay", "meet", "include", "continue",
        "set", "learn", "change", "lead", "understand", "watch", "follow", "stop",
        "create", "speak", "read", "allow", "add", "spend", "grow", "open", "walk",
        "win", "offer", "remember", "love", "consider", "appear", "buy", "wait",
        "serve", "die", "send", "expect", "build", "stay", "fall", "cut", "reach",
        "kill", "remain", "file", "window", "keyboard", "screen", "application", "user",
        "password", "save", "close", "copy", "translate", "language", "english", "spanish"
    };

    private static readonly HashSet<string> FrenchStopwords = new(StringComparer.OrdinalIgnoreCase)
    {
        "le", "les", "des", "du", "au", "aux", "et", "ou", "mais", "donc", "car",
        "dans", "avec", "pour", "sans", "sous", "sur", "chez", "vers", "entre",
        "je", "tu", "il", "elle", "nous", "vous", "ils", "elles", "ce", "cet", "cette",
        "ces", "est", "sont", "avoir", "etre", "être", "faire", "bonjour", "merci",
        "oui", "non", "pas", "plus", "très", "tres", "tout", "tous", "une", "qui",
        "que", "quoi", "comment", "pourquoi", "quand", "où", "mon", "ton", "son"
    };

    private static readonly HashSet<string> GermanStopwords = new(StringComparer.OrdinalIgnoreCase)
    {
        "der", "die", "das", "den", "dem", "des", "ein", "eine", "einen", "einem",
        "einer", "und", "oder", "aber", "nicht", "ich", "du", "er", "sie", "es",
        "wir", "ihr", "ist", "sind", "war", "haben", "sein", "werden", "kann",
        "mit", "auf", "für", "von", "zu", "bei", "nach", "aus", "über", "unter",
        "hallo", "danke", "bitte", "ja", "nein", "sehr", "wie", "was", "warum", "wann"
    };

    private static readonly HashSet<string> PortugueseStopwords = new(StringComparer.OrdinalIgnoreCase)
    {
        "os", "as", "um", "uma", "uns", "umas", "do", "da", "dos", "das", "no", "na",
        "nos", "nas", "ao", "aos", "pelo", "pela", "não", "nao", "sim", "eu", "você",
        "voce", "ele", "ela", "nós", "nos", "eles", "elas", "com", "para", "por",
        "sem", "entre", "sobre", "muito", "mais", "menos", "também", "tambem",
        "olá", "ola", "obrigado", "obrigada", "bom", "boa", "tudo", "bem", "como", "está"
    };

    private static readonly HashSet<string> ItalianStopwords = new(StringComparer.OrdinalIgnoreCase)
    {
        "il", "lo", "gli", "le", "uno", "una", "del", "della", "dei", "degli", "delle",
        "nel", "nella", "sul", "sulla", "che", "chi", "cosa", "come", "dove", "quando",
        "perché", "perche", "io", "tu", "lui", "lei", "noi", "voi", "loro", "sono",
        "siamo", "essere", "avere", "ciao", "grazie", "prego", "buongiorno", "molto",
        "tutto", "tutti", "anche", "questo", "questa", "questi", "queste", "però", "ma"
    };

    private static readonly string[] EnglishContractions =
    [
        "'t", "'s", "'re", "'ve", "'ll", "'m", "'d",
        "\u2019t", "\u2019s", "\u2019re", "\u2019ve", "\u2019ll", "\u2019m", "\u2019d"
    ];

    private static readonly string[] SpanishSuffixes =
    [
        "ción", "sión", "mente", "ando", "iendo", "dad", "tad", "aje",
        "anza", "encia", "ancia", "ismo", "ista", "ábamos", "aremos", "eremos", "iremos"
    ];

    private static readonly string[] EnglishSuffixes =
    [
        "ing", "ness", "ship", "less", "ful", "ould", "tion", "sion", "ght", "ated", "izing"
    ];

    [GeneratedRegex(@"[\p{L}'’]+", RegexOptions.Compiled)]
    private static partial Regex WordRegex();

    /// <summary>
    /// Devuelve (SourceLanguage, TargetLanguage) entre "en" y "es".
    /// Si el texto parece español devuelve ("es", "en"); en caso contrario ("en", "es").
    /// </summary>
    public static (string Source, string Target) DetectEnEs(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return ("en", "es");
        }

        (int esScore, int enScore) = ScoreSpanishVsEnglish(text);
        return esScore > enScore ? ("es", "en") : ("en", "es");
    }

    /// <summary>
    /// Detecta el idioma probable de un texto entre scripts Unicode y los principales idiomas latinos.
    /// Devuelve null si no hay suficiente certeza (dejando la autodetección a la API en la nube).
    /// </summary>
    public static string? DetectLanguage(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        string? scriptLang = DetectByUnicodeScript(text);
        if (scriptLang is not null)
        {
            return scriptLang;
        }

        (int esScore, int enScore) = ScoreSpanishVsEnglish(text);
        int frScore = 0;
        int deScore = 0;
        int ptScore = 0;
        int itScore = 0;

        foreach (char ch in text)
        {
            switch (ch)
            {
                case 'ç' or 'Ç' or 'ã' or 'Ã' or 'õ' or 'Õ':
                    ptScore += 6;
                    if (ch is 'ç' or 'Ç')
                    {
                        frScore += 3;
                    }
                    break;
                case 'ê' or 'Ê' or 'â' or 'Â':
                    ptScore += 3;
                    frScore += 3;
                    break;
                case 'ä' or 'Ä' or 'ö' or 'Ö' or 'ß':
                    deScore += 6;
                    break;
                case 'à' or 'è' or 'ù' or 'î' or 'ô' or 'œ' or 'Œ':
                    frScore += 3;
                    if (ch is 'à' or 'è' or 'ù')
                    {
                        itScore += 2;
                    }
                    break;
                case 'ì' or 'ò':
                    itScore += 5;
                    break;
            }
        }

        string lower = text.ToLowerInvariant();
        if (lower.Contains("c'est", StringComparison.Ordinal) ||
            lower.Contains("qu'", StringComparison.Ordinal) ||
            lower.Contains("j'", StringComparison.Ordinal) ||
            lower.Contains("l'", StringComparison.Ordinal))
        {
            frScore += 3;
        }

        foreach (Match match in WordRegex().Matches(lower))
        {
            string word = match.Value;
            if (word.Length == 0)
            {
                continue;
            }

            if (FrenchStopwords.Contains(word))
            {
                frScore += 3;
            }
            if (GermanStopwords.Contains(word))
            {
                deScore += 3;
            }
            if (PortugueseStopwords.Contains(word))
            {
                ptScore += 3;
            }
            if (ItalianStopwords.Contains(word))
            {
                itScore += 3;
            }
        }

        (string Code, int Score)[] candidates =
        [
            ("es", esScore),
            ("en", enScore),
            ("fr", frScore),
            ("de", deScore),
            ("pt", ptScore),
            ("it", itScore)
        ];

        (string Code, int Score) best = ("", 0);
        int secondBest = 0;

        foreach ((string code, int score) in candidates)
        {
            if (score > best.Score)
            {
                secondBest = best.Score;
                best = (code, score);
            }
            else if (score > secondBest)
            {
                secondBest = score;
            }
        }

        if (best.Score < 2 || best.Score == secondBest)
        {
            return null;
        }

        return best.Code;
    }

    /// <summary>
    /// Resuelve un idioma de origen concreto para APIs que no aceptan "auto" (como MyMemory).
    /// </summary>
    public static string DetectFallbackSourceForMyMemory(string? text, string targetLanguage)
    {
        string? detected = DetectLanguage(text);
        if (!string.IsNullOrEmpty(detected) &&
            !LanguageCatalog.AreSameBaseLanguage(detected, targetLanguage))
        {
            return detected;
        }

        return LanguageCatalog.AreSameBaseLanguage(targetLanguage, "en") ? "es" : "en";
    }

    private static string? DetectByUnicodeScript(string text)
    {
        int kana = 0;
        int hangul = 0;
        int cjk = 0;
        int cyrillic = 0;
        int ukrainianMarkers = 0;
        int arabic = 0;
        int hebrew = 0;
        int greek = 0;
        int thai = 0;
        int devanagari = 0;

        foreach (char ch in text)
        {
            if ((ch >= '\u3040' && ch <= '\u309F') || (ch >= '\u30A0' && ch <= '\u30FF'))
            {
                kana++;
            }
            else if ((ch >= '\uAC00' && ch <= '\uD7AF') || (ch >= '\u1100' && ch <= '\u11FF'))
            {
                hangul++;
            }
            else if (ch >= '\u4E00' && ch <= '\u9FFF')
            {
                cjk++;
            }
            else if (ch >= '\u0400' && ch <= '\u04FF')
            {
                cyrillic++;
                if (ch is 'ї' or 'Ї' or 'є' or 'Є' or 'ґ' or 'Ґ' or 'і' or 'І')
                {
                    ukrainianMarkers++;
                }
            }
            else if (ch >= '\u0600' && ch <= '\u06FF')
            {
                arabic++;
            }
            else if (ch >= '\u0590' && ch <= '\u05FF')
            {
                hebrew++;
            }
            else if (ch >= '\u0370' && ch <= '\u03FF')
            {
                greek++;
            }
            else if (ch >= '\u0E00' && ch <= '\u0E7F')
            {
                thai++;
            }
            else if (ch >= '\u0900' && ch <= '\u097F')
            {
                devanagari++;
            }
        }

        if (kana > 0) return "ja";
        if (hangul > 0) return "ko";
        if (cjk > 0) return "zh-CN";
        if (cyrillic > 0) return ukrainianMarkers > 0 ? "uk" : "ru";
        if (arabic > 0) return "ar";
        if (hebrew > 0) return "he";
        if (greek > 0) return "el";
        if (thai > 0) return "th";
        if (devanagari > 0) return "hi";

        return null;
    }

    private static (int EsScore, int EnScore) ScoreSpanishVsEnglish(string text)
    {
        int esScore = 0;
        int enScore = 0;

        foreach (char ch in text)
        {
            if (ch is 'á' or 'é' or 'í' or 'ó' or 'ú' or 'ü' or 'ñ'
                or 'Á' or 'É' or 'Í' or 'Ó' or 'Ú' or 'Ü' or 'Ñ'
                or '¿' or '¡')
            {
                esScore += 5;
            }
        }

        string lower = text.ToLowerInvariant();

        foreach (string contraction in EnglishContractions)
        {
            if (lower.Contains(contraction, StringComparison.Ordinal))
            {
                enScore += 4;
            }
        }

        foreach (Match match in WordRegex().Matches(lower))
        {
            string word = match.Value;
            if (word.Length == 0)
            {
                continue;
            }

            if (SpanishStopwords.Contains(word))
            {
                esScore += 3;
            }

            if (EnglishStopwords.Contains(word))
            {
                enScore += 3;
            }

            if (word.Length >= 4)
            {
                foreach (string suffix in SpanishSuffixes)
                {
                    if (word.EndsWith(suffix, StringComparison.Ordinal))
                    {
                        esScore += 2;
                        break;
                    }
                }

                foreach (string suffix in EnglishSuffixes)
                {
                    if (word.EndsWith(suffix, StringComparison.Ordinal))
                    {
                        enScore += 2;
                        break;
                    }
                }
            }

            if (word.Contains("th", StringComparison.Ordinal) ||
                word.Contains("wh", StringComparison.Ordinal) ||
                word.Contains("sh", StringComparison.Ordinal) ||
                word.Contains("ck", StringComparison.Ordinal) ||
                word.Contains("oo", StringComparison.Ordinal) ||
                word.Contains("ee", StringComparison.Ordinal))
            {
                enScore += 1;
            }

            if (word.Contains("ñ", StringComparison.Ordinal) ||
                word.Contains("qu", StringComparison.Ordinal) ||
                word.Contains("rr", StringComparison.Ordinal))
            {
                esScore += 1;
            }
        }

        return (esScore, enScore);
    }
}

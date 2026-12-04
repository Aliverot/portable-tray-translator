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
        "el", "él", "la", "los", "las", "un", "una", "unos", "unas", "de", "del", "al",
        "y", "o", "pero", "sino", "porque", "aunque", "como", "cómo", "cuando", "cuándo", "donde", "dónde",
        "quien", "quién", "que", "qué", "cual", "cuál", "cuyo", "este", "esta", "está", "estos", "estas", "ese",
        "esa", "esos", "esas", "aquel", "aquella", "yo", "tu", "tú", "usted", "ustedes",
        "nosotros", "nosotras", "ellos", "ellas", "su", "sus", "nuestro", "nuestra",
        "nuestros", "nuestras", "mi", "mí", "mis", "tus", "para", "por", "con",
        "entre", "sobre", "hacia", "desde", "hasta", "contra", "durante", "mediante",
        "segun", "según", "ante", "bajo", "tras", "muy", "mas", "más", "menos", "tambien", "también", "tampoco",
        "siempre", "nunca", "aqui", "aquí", "alli", "allí", "ahora", "despues", "después", "antes", "luego",
        "entonces", "hola", "gracias", "buenos", "buenas", "dias", "días", "tardes", "noches",
        "favor", "es", "son", "estan", "están", "estoy", "soy", "fue", "fueron", "era", "eran", "estaba",
        "ser", "estar", "haber", "tener", "tengo", "hacer", "hace", "poder", "puede", "puedo", "decir", "ir", "ver",
        "dar", "saber", "querer", "quiero", "llegar", "pasar", "deber", "poner", "parecer",
        "quedar", "creer", "hablar", "llevar", "dejar", "seguir", "encontrar", "llamar",
        "hay", "habia", "había", "hubo", "todo", "toda", "todos", "todas", "nada", "algo",
        "alguien", "nadie", "otro", "otra", "otros", "otras", "mismo", "misma",
        "cada", "solo", "sólo", "solamente", "ademas", "además", "todavia", "todavía", "aun", "aún", "ya", "si", "sí", "quizas", "quizás",
        "claro", "bueno", "bien", "mal", "mejor", "peor", "grande", "pequeno", "pequeño",
        "nuevo", "nueva", "viejo", "vieja", "primer", "primera", "ultimo", "último", "ultima", "última",
        "archivo", "ventana", "teclado", "pantalla", "aplicacion", "aplicación", "usuario", "clave",
        "contrasena", "contraseña", "guardar", "cerrar", "copiar", "traducir", "idioma", "espanol", "español", "ingles", "inglés"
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
        "ces", "est", "sont", "suis", "sommes", "êtes", "était", "été", "avoir", "avez", "avons",
        "etre", "être", "faire", "fait", "peut", "veut", "bonjour", "merci", "ça", "cela",
        "oui", "non", "pas", "plus", "très", "tres", "tout", "tous", "une", "qui",
        "que", "quoi", "comment", "pourquoi", "quand", "où", "mon", "ton", "son",
        "aussi", "encore", "déjà", "après", "beaucoup", "toujours", "jamais", "maintenant", "français"
    };

    private static readonly HashSet<string> GermanStopwords = new(StringComparer.OrdinalIgnoreCase)
    {
        "der", "die", "das", "den", "dem", "des", "ein", "eine", "einen", "einem",
        "einer", "und", "oder", "aber", "nicht", "kein", "keine", "keinen", "ich", "du", "er", "sie", "es",
        "wir", "ihr", "mir", "dir", "mich", "dich", "sich", "ist", "sind", "war", "waren",
        "haben", "sein", "werden", "kann", "können", "möchte", "müssen", "würde", "hätte", "wäre",
        "mit", "auf", "für", "von", "zu", "bei", "nach", "aus", "über", "unter", "auch", "noch", "schon",
        "immer", "hier", "dort", "jetzt", "dann", "wenn", "weil", "dass", "mehr", "viel", "gut", "guten",
        "geht", "tag", "morgen", "abend", "hallo", "danke", "bitte", "ja", "nein", "sehr",
        "wie", "was", "warum", "wann", "mein", "meine", "dein", "unser", "dieser", "diese", "dieses", "deutsch"
    };

    private static readonly HashSet<string> PortugueseStopwords = new(StringComparer.OrdinalIgnoreCase)
    {
        "os", "as", "um", "uma", "uns", "umas", "do", "da", "dos", "das", "no", "na",
        "nos", "nas", "ao", "aos", "pelo", "pela", "não", "nao", "sim", "eu", "você", "vocês",
        "voce", "ele", "ela", "nós", "eles", "elas", "com", "para", "por",
        "sem", "entre", "sobre", "muito", "mais", "menos", "também", "tambem", "então", "porém",
        "olá", "ola", "obrigado", "obrigada", "bom", "boa", "tudo", "bem", "como", "está", "estão",
        "são", "sou", "estou", "foi", "eram", "ter", "tenho", "fazer", "pode", "posso", "quero",
        "ainda", "agora", "depois", "antes", "aqui", "ali", "onde", "quando", "quem", "qual",
        "isso", "isto", "esse", "essa", "este", "esta", "meu", "minha", "seu", "sua", "nosso", "nossa", "português"
    };

    private static readonly HashSet<string> ItalianStopwords = new(StringComparer.OrdinalIgnoreCase)
    {
        "il", "lo", "gli", "le", "uno", "una", "del", "della", "dei", "degli", "delle",
        "dalla", "dallo", "dalle", "dagli", "nel", "nella", "nello", "nelle", "negli",
        "sul", "sulla", "sullo", "sulle", "sugli", "che", "chi", "cosa", "come", "dove", "quando",
        "perché", "perche", "io", "tu", "lui", "lei", "noi", "voi", "loro", "è", "sono", "sei",
        "siamo", "siete", "era", "stato", "stata", "essere", "avere", "ciao", "grazie", "prego",
        "buongiorno", "molto", "poco", "più", "meno", "tutto", "tutti", "anche", "ancora",
        "sempre", "mai", "qui", "lì", "ora", "adesso", "dopo", "prima", "bene", "male", "buono", "buona",
        "questo", "questa", "questi", "queste", "però", "ma", "con", "per", "tra", "fra", "senza",
        "mio", "mia", "tuo", "tua", "suo", "sua", "nostro", "nostra", "italiano"
    };

    private static readonly string[] EnglishContractionSuffixes =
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

    private static readonly string[] PortugueseSuffixes =
    [
        "ção", "ções", "mente", "nho", "nha", "agem", "ável", "ível"
    ];

    private static readonly string[] GermanSuffixes =
    [
        "ung", "keit", "heit", "schaft", "lich", "isch", "chen"
    ];

    private static readonly string[] FrenchSuffixes =
    [
        "eux", "euse", "ment", "ique", "tion", "oir", "eau", "eaux"
    ];

    private static readonly string[] ItalianSuffixes =
    [
        "zione", "zioni", "ezza", "mente", "aggio", "issimo", "issima"
    ];

    [GeneratedRegex(@"[\p{L}'’]+", RegexOptions.Compiled)]
    private static partial Regex WordRegex();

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

        int esScore = 0;
        int enScore = 0;
        int frScore = 0;
        int deScore = 0;
        int ptScore = 0;
        int itScore = 0;

        // Pase único de caracteres para diacríticos exclusivos y compartidos.
        foreach (char ch in text)
        {
            switch (ch)
            {
                // Exclusivos de español
                case 'ñ' or 'Ñ' or '¿' or '¡':
                    esScore += 6;
                    break;

                // Exclusivos de alemán (incluye ü/Ü y ß/ẞ)
                case 'ä' or 'Ä' or 'ö' or 'Ö' or 'ü' or 'Ü' or 'ß' or 'ẞ':
                    deScore += 6;
                    break;

                // Exclusivos de portugués
                case 'ã' or 'Ã' or 'õ' or 'Õ':
                    ptScore += 6;
                    break;

                // Compartido portugués / francés
                case 'ç' or 'Ç':
                    ptScore += 4;
                    frScore += 3;
                    break;

                // Circunflejos compartidos portugués / francés
                case 'ê' or 'Ê' or 'â' or 'Â':
                    ptScore += 3;
                    frScore += 3;
                    break;

                // Exclusivos / muy fuertes en francés
                case 'œ' or 'Œ' or 'î' or 'Î' or 'ô' or 'Ô' or 'û' or 'Û':
                    frScore += 5;
                    break;

                // Graves compartidos francés / italiano
                case 'à' or 'À' or 'è' or 'È' or 'ù' or 'Ù':
                    frScore += 3;
                    itScore += 3;
                    break;

                // Exclusivos / muy fuertes en italiano
                case 'ì' or 'Ì' or 'ò' or 'Ò':
                    itScore += 5;
                    break;

                // Vocales con tilde aguda compartidas: peso ligero compartido
                case 'é' or 'É':
                    esScore += 1;
                    ptScore += 1;
                    frScore += 1;
                    break;

                case 'á' or 'Á' or 'í' or 'Í' or 'ó' or 'Ó' or 'ú' or 'Ú':
                    esScore += 1;
                    ptScore += 1;
                    break;
            }
        }

        string lower = text.ToLowerInvariant();

        // Pase único de palabras para stopwords, contracciones, sufijos y dígrafos.
        foreach (Match match in WordRegex().Matches(lower))
        {
            string word = match.Value;
            if (word.Length == 0)
            {
                continue;
            }

            // Contracciones / elisiones
            if (word == "c'est" || word == "c\u2019est")
            {
                frScore += 5;
            }
            else if (word.StartsWith("qu'", StringComparison.Ordinal) ||
                     word.StartsWith("qu\u2019", StringComparison.Ordinal) ||
                     word.StartsWith("j'", StringComparison.Ordinal) ||
                     word.StartsWith("j\u2019", StringComparison.Ordinal) ||
                     word.StartsWith("n'", StringComparison.Ordinal) ||
                     word.StartsWith("n\u2019", StringComparison.Ordinal))
            {
                frScore += 4;
            }
            else if (word.StartsWith("d'", StringComparison.Ordinal) ||
                     word.StartsWith("d\u2019", StringComparison.Ordinal) ||
                     word.StartsWith("l'", StringComparison.Ordinal) ||
                     word.StartsWith("l\u2019", StringComparison.Ordinal))
            {
                frScore += 2;
                itScore += 1;
            }

            if (word.Length >= 3)
            {
                foreach (string contraction in EnglishContractionSuffixes)
                {
                    if (word.EndsWith(contraction, StringComparison.Ordinal))
                    {
                        enScore += 4;
                        break;
                    }
                }
            }

            // Stopwords
            if (SpanishStopwords.Contains(word)) esScore += 3;
            if (EnglishStopwords.Contains(word)) enScore += 3;
            if (FrenchStopwords.Contains(word)) frScore += 3;
            if (GermanStopwords.Contains(word)) deScore += 3;
            if (PortugueseStopwords.Contains(word)) ptScore += 3;
            if (ItalianStopwords.Contains(word)) itScore += 3;

            // Sufijos y dígrafos
            if (word.Length >= 4)
            {
                if (EndsWithAny(word, SpanishSuffixes)) esScore += 2;
                if (EndsWithAny(word, EnglishSuffixes)) enScore += 2;
                if (EndsWithAny(word, PortugueseSuffixes)) ptScore += 2;
                if (EndsWithAny(word, GermanSuffixes)) deScore += 2;
                if (EndsWithAny(word, FrenchSuffixes)) frScore += 2;
                if (EndsWithAny(word, ItalianSuffixes)) itScore += 2;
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

            if (word.Contains("sch", StringComparison.Ordinal) ||
                word.Contains("tz", StringComparison.Ordinal))
            {
                deScore += 2;
            }

            if (word.Contains("nh", StringComparison.Ordinal) ||
                word.Contains("lh", StringComparison.Ordinal))
            {
                ptScore += 2;
            }

            if (word.Contains("rr", StringComparison.Ordinal))
            {
                esScore += 1;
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

        // Exigir puntuación y margen suficientes en alfabeto latino para evitar falsos positivos.
        if (best.Score < 4 || best.Score < secondBest + 2)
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

    private static bool EndsWithAny(string word, string[] suffixes)
    {
        foreach (string suffix in suffixes)
        {
            if (word.EndsWith(suffix, StringComparison.Ordinal))
            {
                return true;
            }
        }
        return false;
    }

    private static string? DetectByUnicodeScript(string text)
    {
        int latin = 0;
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
            if ((ch >= 'A' && ch <= 'Z') || (ch >= 'a' && ch <= 'z') ||
                (ch >= '\u00C0' && ch <= '\u024F') || (ch >= '\u1E00' && ch <= '\u1EFF'))
            {
                latin++;
            }
            else if ((ch >= '\u3040' && ch <= '\u309F') || (ch >= '\u30A0' && ch <= '\u30FF'))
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

        int nonLatin = kana + hangul + cjk + cyrillic + arabic + hebrew + greek + thai + devanagari;
        if (nonLatin == 0)
        {
            return null;
        }

        int totalLetters = latin + nonLatin;
        bool hasSignificantNonLatin =
            (nonLatin >= 2 && (nonLatin * 100 / Math.Max(1, totalLetters)) >= 25) ||
            (totalLetters <= 4 && nonLatin >= 1);

        if (!hasSignificantNonLatin)
        {
            return null;
        }

        // Seleccionar el script no latino predominante (en japonés kana + kanji se agrupan).
        int japaneseCount = kana > 0 ? kana + cjk : 0;
        int chineseCount = kana > 0 ? 0 : cjk;

        (string Code, int Count)[] scripts =
        [
            ("ja", japaneseCount),
            ("ko", hangul),
            ("zh-CN", chineseCount),
            (ukrainianMarkers > 0 ? "uk" : "ru", cyrillic),
            ("ar", arabic),
            ("he", hebrew),
            ("el", greek),
            ("th", thai),
            ("hi", devanagari)
        ];

        string? winner = null;
        int maxCount = 0;
        foreach ((string code, int count) in scripts)
        {
            if (count > maxCount)
            {
                maxCount = count;
                winner = code;
            }
        }

        return winner;
    }
}

namespace TraductorRapido.Models;

public enum ProviderMode
{
    Auto,
    Google,
    MyMemory,
    Lingva,
    DeepL,
    Azure
}

public static class ProviderModeHelper
{
    private static readonly (ProviderMode Mode, string ConfigKey, string ProviderId, string DisplayLabel)[] Entries =
    [
        (ProviderMode.Auto, "Auto", "auto", "Auto (Sin clave primero)"),
        (ProviderMode.Google, "Google", "google", "Google"),
        (ProviderMode.MyMemory, "MyMemory", "mymemory", "MyMemory"),
        (ProviderMode.Lingva, "Lingva", "lingva", "Lingva"),
        (ProviderMode.DeepL, "DeepL", "deepl", "DeepL (API)"),
        (ProviderMode.Azure, "Azure", "azure", "Azure (API)")
    ];

    public static IReadOnlyList<ProviderMode> AllModes { get; } =
    [
        ProviderMode.Auto,
        ProviderMode.Google,
        ProviderMode.MyMemory,
        ProviderMode.Lingva,
        ProviderMode.DeepL,
        ProviderMode.Azure
    ];

    public static string ToConfigKey(ProviderMode mode)
    {
        foreach (var entry in Entries)
        {
            if (entry.Mode == mode)
            {
                return entry.ConfigKey;
            }
        }
        return "Auto";
    }

    public static string ToProviderId(ProviderMode mode)
    {
        foreach (var entry in Entries)
        {
            if (entry.Mode == mode)
            {
                return entry.ProviderId;
            }
        }
        return "auto";
    }

    public static string ToDisplayLabel(ProviderMode mode)
    {
        foreach (var entry in Entries)
        {
            if (entry.Mode == mode)
            {
                return entry.DisplayLabel;
            }
        }
        return "Auto (Sin clave primero)";
    }

    public static ProviderMode FromConfigKey(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return ProviderMode.Auto;
        }

        string trimmed = value.Trim();
        foreach (var entry in Entries)
        {
            if (string.Equals(entry.ConfigKey, trimmed, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(entry.ProviderId, trimmed, StringComparison.OrdinalIgnoreCase) ||
                string.Equals(entry.DisplayLabel, trimmed, StringComparison.OrdinalIgnoreCase))
            {
                return entry.Mode;
            }
        }

        return ProviderMode.Auto;
    }

    public static ProviderMode FromDisplayLabel(string? label) => FromConfigKey(label);

    public static int IndexOf(ProviderMode mode)
    {
        for (int i = 0; i < AllModes.Count; i++)
        {
            if (AllModes[i] == mode)
            {
                return i;
            }
        }

        return -1;
    }
}

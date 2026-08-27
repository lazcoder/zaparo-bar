using System.Windows.Input;

namespace ZaparoBar.Native;

/// <summary>
/// One key combination, in the form a person types it: "F8", "Ctrl+Shift+V". Stored as that
/// string rather than as numbers, so a settings file stays readable and hand-editable.
/// </summary>
public readonly record struct Hotkey(ModifierKeys Modifiers, Key Key)
{
    public bool IsSet => Key != Key.None;

    /// <summary>
    /// Parses what was saved. Anything unrecognisable comes back as <paramref name="fallback"/>:
    /// a typo in the settings file must not cost the key altogether.
    /// </summary>
    public static Hotkey Parse(string? text, Hotkey fallback)
    {
        if (string.IsNullOrWhiteSpace(text)) return fallback;

        ModifierKeys modifiers = ModifierKeys.None;
        Key key = Key.None;

        foreach (string raw in text.Split('+', StringSplitOptions.RemoveEmptyEntries))
        {
            string part = raw.Trim();

            switch (part.ToLowerInvariant())
            {
                case "ctrl" or "control": modifiers |= ModifierKeys.Control; continue;
                case "shift": modifiers |= ModifierKeys.Shift; continue;
                case "alt": modifiers |= ModifierKeys.Alt; continue;
                case "win" or "windows": modifiers |= ModifierKeys.Windows; continue;
            }

            if (Enum.TryParse(part, ignoreCase: true, out Key parsed)) key = parsed;
        }

        return key == Key.None ? fallback : new Hotkey(modifiers, key);
    }

    /// <summary>The same string back again, normalised — modifiers in a fixed order.</summary>
    public override string ToString()
    {
        if (!IsSet) return "";

        var parts = new List<string>();
        if (Modifiers.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (Modifiers.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (Modifiers.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (Modifiers.HasFlag(ModifierKeys.Windows)) parts.Add("Win");

        parts.Add(Key.ToString());
        return string.Join("+", parts);
    }
}

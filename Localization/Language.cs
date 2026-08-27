using System.Windows;
using ZaparoBar.Settings;

namespace ZaparoBar.Localization;

/// <summary>One language the interface can be shown in.</summary>
public sealed record LanguageChoice(string Tag, string Name, string FlagAsset);

/// <summary>
/// Swaps the interface language at runtime. The strings live in a merged ResourceDictionary, so
/// everything bound with <c>DynamicResource</c> re-reads itself the moment the dictionary is
/// replaced — no window has to be rebuilt, and nothing has to know a change happened.
/// </summary>
public static class Language
{
    public static readonly IReadOnlyList<LanguageChoice> All =
    [
        new("en", "English", "en.png"),
        new("tr", "Türkçe", "tr.png")
    ];

    /// <summary>The tag in use. Never empty: an unknown one falls back to English.</summary>
    public static string Current { get; private set; } = "en";

    /// <summary>
    /// Applies the saved language, or the closest match to what Windows is set to. A Turkish
    /// Windows getting a Turkish bar on first run is worth the one guess.
    /// </summary>
    public static void ApplySaved()
    {
        string saved = AppSettings.Current.Language.Trim();

        if (saved.Length == 0)
        {
            string system = System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
            saved = All.Any(l => l.Tag == system) ? system : "en";
        }

        Apply(saved);
    }

    public static void Apply(string tag)
    {
        LanguageChoice choice = All.FirstOrDefault(l => l.Tag == tag) ?? All[0];
        Current = choice.Tag;

        var dictionary = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/Localization/Strings.{choice.Tag}.xaml")
        };

        System.Collections.ObjectModel.Collection<ResourceDictionary> merged = Application.Current.Resources.MergedDictionaries;

        // Exactly one language dictionary is merged at a time; the old one goes as the new
        // one arrives, or every lookup would keep finding whichever was added first.
        for (int i = merged.Count - 1; i >= 0; i--)
        {
            if (merged[i].Source?.OriginalString.Contains("/Strings.", StringComparison.Ordinal) == true)
                merged.RemoveAt(i);
        }

        merged.Add(dictionary);
    }

    /// <summary>
    /// One string by key, for the messages that are built in code rather than declared in XAML.
    /// A missing key returns the key itself: an untranslated line is a visible bug, not a blank.
    /// </summary>
    public static string Get(string key) =>
        Application.Current?.TryFindResource(key) as string ?? key;

    /// <summary>The same, with the placeholders filled in.</summary>
    public static string Format(string key, params object?[] values) =>
        string.Format(Get(key), values);
}

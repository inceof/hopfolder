using System.Globalization;

namespace KlasorGecis;

/// <summary>
/// A new installation starts in the Windows language. Someone who has used the application
/// before keeps their language even without a preference file, so the activity log counts too.
/// </summary>
internal static class FirstRun
{
    /// <summary>Must run before the first log line is written. Returns whether this is the first start.</summary>
    internal static bool Prepare(string profileDirectory, CultureInfo windowsLanguage)
    {
        string preferences = Path.Combine(profileDirectory, "folders.json");
        if (File.Exists(preferences) || File.Exists(Path.Combine(profileDirectory, "activity.log"))) return false;
        // The only preference write at startup: a later start could not tell that this was a new user.
        if (!new PreferencesStore(preferences).SetLanguage(LanguageFor(windowsLanguage), out _))
            Diagnostics.Write("first-run", "The initial language could not be saved.");
        return true;
    }

    internal static string LanguageFor(CultureInfo windowsLanguage)
    {
        for (var culture = windowsLanguage; culture.Name.Length > 0; culture = culture.Parent)
        {
            if (Localizer.IsSupported(culture.Name)) return culture.Name;
            // Traditional Chinese has its own parent and falls back to English.
            if (culture.Name == "zh-Hans") return "zh-CN";
        }
        return "en";
    }

    /// <summary>Windows shows only about four lines of a notice; the shortcut at the end must stay visible.</summary>
    internal static string Notice(string shortcut) =>
        Localizer.F("Aç / Kaydet penceresinin yanında bir klasör satırı çıkar. Explorer'daki klasöre geçmek için ilk düğmesine tıklayın veya {0} kullanın.", shortcut);
}

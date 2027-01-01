using System.Globalization;
using System.Reflection;
using HopFolder;

internal static class FirstRunTests
{
    internal static void Run(Action<string, Func<bool>> check)
    {
        check("Windows languages map to the matching application language and others to English", () =>
            new[] { ("tr-TR", "tr"), ("en-GB", "en"), ("es-MX", "es"), ("ar-EG", "ar"), ("hi-IN", "hi"), ("zh-CN", "zh-CN"),
                ("zh-SG", "zh-CN"), ("zh-TW", "en"), ("de-DE", "en"), ("", "en") }
                .All(pair => FirstRun.LanguageFor(CultureInfo.GetCultureInfo(pair.Item1)) == pair.Item2));
        check("a new profile keeps the Windows language after its second start", () => PreferencesTests.WithFile(path =>
        {
            string profile = Path.GetDirectoryName(path)!;
            return FirstRun.Prepare(profile, CultureInfo.GetCultureInfo("es-ES")) && new PreferencesStore(path).Current.Language == "es" &&
                !FirstRun.Prepare(profile, CultureInfo.GetCultureInfo("de-DE")) && new PreferencesStore(path).Current.Language == "es";
        }));
        check("a new profile in a folder that does not exist yet is a first start", () => PreferencesTests.WithFile(path =>
        {
            string profile = Path.Combine(Path.GetDirectoryName(path)!, "Yeni Çınar");
            return FirstRun.Prepare(profile, CultureInfo.GetCultureInfo("en-US")) &&
                new PreferencesStore(Path.Combine(profile, "folders.json")).Current.Language == "en";
        }));
        check("an existing user without a preference file keeps Turkish and gets no file", () => PreferencesTests.WithFile(path =>
        {
            string profile = Path.GetDirectoryName(path)!;
            File.WriteAllText(Path.Combine(profile, "activity.log"), "started");
            return !FirstRun.Prepare(profile, CultureInfo.GetCultureInfo("en-US")) && !File.Exists(path) &&
                new PreferencesStore(path).Current.Language == "tr";
        }));
        check("an existing or damaged preference file is left exactly as it is", () => PreferencesTests.WithFile(path =>
        {
            foreach (string original in new[] { "{\"Version\":1,\"Favorites\":[],\"Recent\":[]}", "{broken-json", "" })
            {
                File.WriteAllText(path, original);
                if (FirstRun.Prepare(Path.GetDirectoryName(path)!, CultureInfo.GetCultureInfo("en-US")) || File.ReadAllText(path) != original) return false;
            }
            return true;
        }));
        check("a user of the earlier name keeps that preference folder and a new user gets the new one", () => PreferencesTests.WithFile(path =>
        {
            string data = Path.GetDirectoryName(path)!, current = Path.Combine(data, "HopFolder"), earlier = Path.Combine(data, "KlasorGecis");
            bool newUser = ProfilePaths.DefaultIn(data) == current && !Directory.Exists(current);
            Directory.CreateDirectory(earlier);
            bool earlierUser = ProfilePaths.DefaultIn(data) == earlier;
            Directory.CreateDirectory(current);
            return newUser && earlierUser && ProfilePaths.DefaultIn(data) == current;
        }));
        check("no text shows the earlier application name", () => Localizer.Catalog.All(entry =>
            entry.Value.Values.Append(entry.Key).All(text => !text.Contains("Klasör Geçiş") && !text.Contains("KlasorGecis"))));
        check("the first start notice names the shortcut in every language", () =>
        {
            string previous = Localizer.Current;
            try
            {
                var texts = new List<string>();
                foreach (var language in Localizer.Languages) { Localizer.SetCurrent(language.Code); texts.Add(FirstRun.Notice("Ctrl+Alt+K")); }
                // A notice shows about 160 characters; a longer text hid the shortcut at its end.
                return texts.Distinct().Count() == texts.Count && texts.All(t => t.Contains("Ctrl+Alt+K") && t.Length <= 145);
            }
            finally { Localizer.SetCurrent(previous); }
        });
        check("only a first start shows the notice", () => PreferencesTests.WithFile(path =>
            Notice(path, firstRun: true) == FirstRun.Notice(ShortcutBinding.Default.DisplayText) && Notice(path, firstRun: false) == ""));
    }

    private static string Notice(string path, bool firstRun) => ReliabilityTests.InSta(() =>
    {
        using var context = new FolderAppContext(Path.Combine(Path.GetDirectoryName(path)!, "shortcut.json"), new ReliabilityTests.EmptySource(), firstRun);
        var tray = (NotifyIcon)typeof(FolderAppContext).GetField("_tray", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(context)!;
        return tray.BalloonTipText;
    });
}

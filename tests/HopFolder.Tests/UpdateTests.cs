using System.Diagnostics;
using HopFolder;

/// <summary>No test reaches the network: each one brings its own answer.</summary>
internal static class UpdateTests
{
    private static readonly Version Installed = new(0, 7, 0, 0);
    private static string Release(string tag, bool draft = false, int files = 1, bool preview = true) =>
        $$"""{"tag_name":"{{tag}}","draft":{{(draft ? "true" : "false")}},"prerelease":{{(preview ? "true" : "false")}},"assets":[{{string.Join(',', Enumerable.Repeat("{}", files))}}]}""";
    private static string List(params string[] releases) => "[" + string.Join(',', releases) + "]";

    internal static void Run(Action<string, Func<bool>> check)
    {
        check("the newest release is found by number, not by order or text", () =>
            UpdateCheck.Newest(List(Release("v0.9.0"), Release("v0.10.0"), Release("v0.8.1", preview: false))) == new Version(0, 10, 0));
        check("drafts, releases without files and unexpected tags are ignored", () =>
            UpdateCheck.Newest(List(Release("v2.0.0", draft: true), Release("v3.0.0", files: 0), Release("v4.0"), Release("5.0.0"), Release("v6.0.0/../evil"), Release("v0.7.1"), "{}", "7")) == new Version(0, 7, 1) &&
            UpdateCheck.Newest("[]") is null);
        check("the download page is always a release page of this project", () =>
            UpdateCheck.PageOf(new(0, 8, 0)) == "https://github.com/inceof/hopfolder/releases/tag/v0.8.0");
        check("the same or an older release is not offered", () => PreferencesTests.WithFile(path =>
            new[] { ("v0.7.0", false), ("v0.6.0", false), ("v0.7.1", true) }.All(pair =>
            {
                var updates = new UpdateCheck(Path.Combine(Path.GetDirectoryName(path)!, pair.Item1 + ".json"), Installed, _ => Task.FromResult(List(Release(pair.Item1))));
                updates.Check(default).Wait(); return updates.Available is not null == pair.Item2;
            })));
        check("GitHub is asked once a day, also after a restart, and a wrong clock does not stop it", () => PreferencesTests.WithFile(path =>
        {
            string file = Path.Combine(Path.GetDirectoryName(path)!, "update.json"); int requests = 0; var time = new DateTimeOffset(2027, 1, 1, 9, 0, 0, TimeSpan.Zero);
            UpdateCheck Start() => new(file, Installed, _ => { requests++; return Task.FromResult(List(Release("v0.8.0"))); }, () => time);
            void Ask() => Start().Check(default).Wait();
            Ask(); Ask(); time += TimeSpan.FromHours(23); Ask(); if (requests != 1) return false;
            time += TimeSpan.FromHours(1); Ask(); if (requests != 2) return false;
            time -= TimeSpan.FromDays(400); Ask(); return requests == 3 && Start().Available == new Version(0, 8, 0);
        }));
        check("without a connection or with a strange answer nothing is offered and the next call tries again", () => PreferencesTests.WithFile(path =>
        {
            foreach (var answer in new Func<Task<string>>[] { () => throw new HttpRequestException("offline"), () => throw new TaskCanceledException(), () => Task.FromResult("<html>"), () => Task.FromResult("{\"message\":\"rate limit\"}") })
            {
                string file = Path.Combine(Path.GetDirectoryName(path)!, "update.json");
                var updates = new UpdateCheck(file, Installed, _ => answer());
                updates.Check(default).Wait(); if (updates.Available is not null || !updates.Due || File.Exists(file)) return false;
            }
            return true;
        }));
        check("a damaged record is replaced", () => PreferencesTests.WithFile(path =>
        {
            string file = Path.Combine(Path.GetDirectoryName(path)!, "update.json"); File.WriteAllText(file, "{bozuk");
            var updates = new UpdateCheck(file, Installed, _ => Task.FromResult(List(Release("v0.8.0")))); updates.Check(default).Wait();
            return new UpdateCheck(file, Installed).Available == new Version(0, 8, 0);
        }));
        check("the setting is on for existing preferences, can be turned off and keeps the rest", () => PreferencesTests.WithFile(path =>
        {
            File.WriteAllText(path, "{\"Version\":1,\"Language\":\"en\",\"Favorites\":[{\"Path\":\"D:\\\\Çınar\",\"DisplayName\":\"Çınar\"}],\"Recent\":[]}");
            var store = new PreferencesStore(path);
            return store.Current.UpdateCheckEnabled && store.SetUpdateCheck(false, out _) &&
                new PreferencesStore(path).Current is { UpdateCheckEnabled: false, Language: "en", Favorites: [{ DisplayName: "Çınar" }] };
        }));
        check("a new release is announced once and stays in the tray menu and the settings", () => WithApp((context, tray, requests) =>
        {
            string opened = ""; context.OpenPage = address => opened = address;
            Wait(context.CheckForUpdate());
            string first = tray.BalloonTipText; tray.BalloonTipText = "önceki";
            Wait(context.CheckForUpdate());
            context.OpenDownloadPage();
            return first == "İndirme sayfasını açmak için tıklayın." && tray.BalloonTipTitle == "HopFolder 99.0.0 çıktı." && tray.BalloonTipText == "önceki" && requests() == 1 &&
                MenuLine(tray) == "HopFolder 99.0.0 sürümünü indir" && context.ReadSettings().NewVersion == new Version(99, 0, 0) &&
                opened == "https://github.com/inceof/hopfolder/releases/tag/v99.0.0";
        }));
        check("turned off, nothing is asked or shown; turned on, it is asked at once", () => WithApp((context, tray, requests) =>
        {
            context.SetUpdateCheck(false); Wait(context.CheckForUpdate());
            if (requests() != 0 || MenuLine(tray) is not null) return false;
            context.SetUpdateCheck(true); Until(() => MenuLine(tray) is not null);
            if (requests() != 1) return false;
            context.SetUpdateCheck(false);
            return MenuLine(tray) is null && context.ReadSettings() is { UpdateCheck: false, NewVersion: null };
        }));
        check("nothing is asked while the preferences, and so the person's choice, cannot be read", () => WithApp((context, tray, requests) =>
        {
            Wait(context.CheckForUpdate());
            return requests() == 0 && MenuLine(tray) is null && context.ReadSettings() is { UpdateCheck: false, NewVersion: null };
        }, "{bozuk"));
        check("the settings row names the installed version and offers a newer one", () => WithApp((context, _, _) =>
        {
            using var window = new SettingsWindow(context);
            string Text() => window.Controls.Find("UpdateState", true).Single().Text;
            bool Offered() => window.Controls.Find("DownloadUpdate", true).Single().Enabled;
            bool before = Text().EndsWith(UpdateCheck.Installed.ToString(3)) && !Offered();
            context.SetUpdateCheck(false); window.RefreshState(); before &= Text() == "Sürümünüz: " + UpdateCheck.Installed.ToString(3);
            context.SetUpdateCheck(true); Until(() => context.ReadSettings().NewVersion is not null); window.RefreshState();
            return before && Text() == "HopFolder 99.0.0 çıktı." && Offered() && ((CheckBox)window.Controls.Find("Setting_updates", true).Single()).Checked;
        }));
    }

    private static string? MenuLine(NotifyIcon tray) => tray.ContextMenuStrip!.Items["NewVersion"] is { Available: true } item ? item.Text : null;
    private static bool WithApp(Func<FolderAppContext, NotifyIcon, Func<int>, bool> test, string? preferences = null) => ReliabilityTests.InSta(() => PreferencesTests.WithFile(path =>
    {
        string folder = Path.GetDirectoryName(path)!; int requests = 0;
        if (preferences is not null) File.WriteAllText(path, preferences);
        var updates = new UpdateCheck(Path.Combine(folder, "update.json"), UpdateCheck.Installed, _ => { requests++; return Task.FromResult(List(Release("v99.0.0"))); });
        using var context = new FolderAppContext(Path.Combine(folder, "shortcut.json"), new ReliabilityTests.EmptySource(), updates: updates);
        var tray = (NotifyIcon)DialogTests.Field(context, "_tray");
        // A hidden icon keeps the texts of a notice without showing it to the person at this computer.
        tray.Visible = false;
        return test(context, tray, () => requests);
    }));
    private static void Wait(Task task) { Until(() => task.IsCompleted); task.GetAwaiter().GetResult(); }
    private static void Until(Func<bool> done)
    {
        for (var watch = Stopwatch.StartNew(); !done(); Thread.Sleep(5))
        {
            if (watch.Elapsed > TimeSpan.FromSeconds(10)) throw new TimeoutException();
            Application.DoEvents();
        }
    }
}

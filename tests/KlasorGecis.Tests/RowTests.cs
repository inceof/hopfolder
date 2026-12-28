using System.Reflection;
using KlasorGecis;

internal static class RowTests
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
    private static FolderLocation Open(string path, int window = 1) => new(window, 1, path, FolderChoice.NameOf(path));
    private static readonly FolderLocation Katalog = Open(@"D:\Projeler\Katalog 2026"), Faturalar = Open(@"D:\Muhasebe\Faturalar", 2), Foto = Open(@"E:\Fotoğraflar", 3), Sekme = Open(@"D:\Arka Ş");
    private static readonly FavoriteFolder Sablon = new(@"D:\Ortak\Şablonlar", "Şablonlar"), Logo = new(@"D:\Ortak\Logo", "Logolar");
    private static RecentFolder Recent(string path) => new(path, null, DateTimeOffset.UnixEpoch);
    private static string Names(IEnumerable<FolderChoice> choices) => string.Join("|", choices.Select(c => c.Name));

    internal static void Run(Action<string, Func<bool>> check)
    {
        check("the row offers the front folder, the next open one and the first favorite", () =>
            Names(RowChoices.Build([Katalog, Faturalar, Foto], [Sekme], [Sablon, Logo], [])) == "Katalog 2026|Faturalar|Şablonlar");
        check("a background tab takes the second place only when no other window is open", () =>
            Names(RowChoices.Build([Katalog], [Sekme], [Sablon], [])) == "Katalog 2026|Arka Ş|Şablonlar");
        check("without a favorite the third place shows the next open folder", () =>
            Names(RowChoices.Build([Katalog, Faturalar, Foto], [Sekme], [], [])) == "Katalog 2026|Faturalar|Fotoğraflar" &&
            Names(RowChoices.Build([Katalog, Faturalar], [Sekme], [], [])) == "Katalog 2026|Faturalar|Arka Ş");
        check("the row never repeats a folder", () =>
            Names(RowChoices.Build([Katalog, Open(Katalog.Path.ToLowerInvariant(), 5), Faturalar], [], [new(Faturalar.Path, "Fatura favorisi"), Sablon], [])) == "Katalog 2026|Faturalar|Şablonlar" &&
            Names(RowChoices.Build([Katalog], [], [], [])) == "Katalog 2026");
        check("without Explorer the row shows favorites first, then recent folders", () =>
            Names(RowChoices.Build([], [Sekme], [Sablon], [Recent(Sablon.Path), Recent(@"D:\Son 1"), Recent(@"D:\Son 2"), Recent(@"D:\Son 3")])) == "Şablonlar|Son 1|Son 2" &&
            RowChoices.Build([], [Sekme], [], []).Count == 0);
        check("folders with the same name are told apart by the folder above", () =>
            FolderChoice.Labels(RowChoices.Build([Open(@"D:\A\Teslim"), Open(@"D:\B\Teslim", 2)], [], [Sablon], [])).SequenceEqual(["Teslim (A)", "Teslim (B)", "Şablonlar"]) &&
            FolderChoice.Labels(RowChoices.Build([Open(@"D:\A\X\Teslim"), Open(@"D:\B\X\Teslim", 2)], [], [], [])).SequenceEqual([@"Teslim (D:\A\X)", @"Teslim (D:\B\X)"]));
        check("the row fits its limit in every language, state and screen scale", () => InEveryLanguage(() => WithBar(bar =>
        {
            foreach (int dpi in new[] { 96, 120, 144, 192 })
                foreach (int width in new[] { 240, 300, 360, 420, 500 })
                {
                    int limit = width * dpi / 96;
                    foreach (string? previous in new[] { null, @"D:\Eski" })
                    {
                        bar.SetContent(Long(previous));
                        foreach (string? message in new[] { null, "Mart ayı faturaları ve makbuzlar bulunamadı", new string('Ş', 200) })
                        {
                            bar.SetStatus(message, message is not null, canRetry: true);
                            var (anchor, size) = bar.Measure(dpi, limit);
                            if (anchor > limit || size > limit || size <= 0) throw new Exception($"{Localizer.Current} dpi={dpi} limit={limit} anchor={anchor} width={size} message={message?.Length}");
                        }
                        bar.SetStatus(null, false);
                    }
                }
            return true;
        })));
        check("the way back never moves the buttons before it", () => WithBar(bar =>
        {
            foreach (int limit in new[] { 260, 330, 400, 500 })
            {
                bar.SetContent(Long(null)); var before = (bar.Measure(96, limit).Anchor, Bounds(bar));
                bar.SetContent(Long(@"D:\Eski"));
                if (bar.Measure(96, limit).Anchor != before.Anchor || !Bounds(bar).Take(before.Item2.Length).SequenceEqual(before.Item2)) return false;
            }
            return true;
        }));
        check("in a narrow dialog the side folders move to the menu", () => WithBar(bar =>
        {
            bar.SetContent(Long(null));
            bar.Measure(96, 500); if (bar.VisibleChoices.Count != 3) return false;
            bar.Measure(96, 240); return bar.VisibleChoices.Count == 1;
        }));
        check("a failed switch names its folder and the retry stays reachable in the narrowest row", () => WithBar(bar =>
        {
            int retries = 0; bar.RetryRequested += () => retries++;
            bar.SetContent(Long(@"D:\Eski")); bar.SetStatus("Faturalar bulunamadı", true, canRetry: true);
            bar.Measure(96, 240); Apply(bar);
            var message = Button(bar, "RowMessage");
            Click(message);
            return Shown(message) && message.AccessibleName == "Faturalar bulunamadı Yeniden dene" && retries == 1 && bar.VisibleChoices.Count <= 1;
        }));
        check("a message without a retry does nothing when clicked", () => WithBar(bar =>
        {
            int retries = 0; bar.RetryRequested += () => retries++;
            bar.SetContent(Long(null)); bar.SetStatus("Bilgi", true); Click(Button(bar, "RowMessage"));
            return retries == 0 && !Button(bar, "RowMessage").Enabled;
        }));
        check("only the used button shows the progress and the whole row waits", () => WithBar(bar =>
        {
            bar.SetContent(Long(null)); bar.Measure(96, 500);
            string Working() => string.Join("|", bar.Controls.Cast<Control>().Where(c => (bool)c.GetType().GetField("Working", Fields)!.GetValue(c)!).Select(c => c.Name));
            bar.BeginProgress("Klasöre geçiliyor…", null); if (Working() != "NavigateFolderButton" || bar.Controls.Cast<Control>().Any(c => c.Enabled)) return false;
            bar.EndProgress(); if (Working() != "") return false;
            bar.BeginProgress("Klasöre geçiliyor…", FolderRequest.Saved(FolderOrigin.Favorite, Sablon.Path)); if (Working() != "ThirdFolderButton") return false;
            bar.EndProgress(); bar.BeginProgress("Klasöre geçiliyor…", FolderRequest.Saved(FolderOrigin.Recent, @"D:\Menüden")); return Working() == "OtherFoldersButton";
        }));
        check("the front folder is read again and the other buttons ask for exactly their folder", () => WithBar(bar =>
        {
            var asked = new List<FolderRequest?>(); bar.NavigateRequested += asked.Add;
            bar.SetContent(Long(null));
            typeof(FolderBar).GetMethod("Choose", Fields)!.Invoke(bar, [1]);
            // A hidden row never navigates.
            if (asked.Count != 0) return false;
            bar.Location = new Point(-4000, -4000); bar.Show();
            foreach (int i in new[] { 0, 1, 2 }) typeof(FolderBar).GetMethod("Choose", Fields)!.Invoke(bar, [i]);
            return asked is [null, { Origin: FolderOrigin.OpenExplorer }, { Origin: FolderOrigin.Favorite }] && asked[2]!.Path == Sablon.Path;
        }));
        check("the menu leaves out folders that already have a button in the row", () => ReliabilityTests.InSta(() => PreferencesTests.WithFile(path =>
        {
            var store = new PreferencesStore(path);
            store.AddFavorite(Sablon.Path, Sablon.DisplayName, out _); store.AddFavorite(Logo.Path, Logo.DisplayName, out _);
            store.SetHistory(true, out _); store.RecordSuccess(Logo.Path, null, store.HistoryEpoch, out _); store.RecordSuccess(@"D:\Son", null, store.HistoryEpoch, out _);
            using var menu = new ContextMenuStrip();
            FolderMenu.Populate(menu, [Katalog, Faturalar, Foto], store, null, Katalog, _ => { }, _ => { }, 700, () => { }, [Sekme], RowChoices.Build([Katalog, Faturalar, Foto], [Sekme], store.Current.Favorites, []));
            ((ToolStripMenuItem)menu.Items["RecentFolders"]!).PerformClick();
            var toggle = menu.Items["ToggleFavorite"]!; var gear = menu.Items["FolderSettings"]!;
            return string.Join("|", menu.Items.Cast<ToolStripItem>().Where(i => i.Available && i.Tag is FolderRequest).Select(i => i.Text)) == "Fotoğraflar|Arka Ş|Logolar|Son" &&
                toggle.Text == "Katalog 2026 klasörünü favoriye ekle" && gear.AccessibleName == "Ayarlar";
        })));
        check("a long folder name never hides the favorite command", () => InEveryLanguage(() => PreferencesTests.WithFile(path =>
        {
            using var menu = new ContextMenuStrip(); var folder = Open(@"D:\Müşteri sunumları ve onaylanan bütün teslim dosyaları");
            FolderMenu.Populate(menu, [folder], new PreferencesStore(path), null, folder, _ => { }, _ => { }, 700, () => { });
            var toggle = menu.Items["ToggleFavorite"]!; string end = Localizer.T("{0} klasörünü favoriye ekle").Split("{0}")[^1];
            return toggle.Text!.Contains('…') && toggle.Text.EndsWith(end, StringComparison.Ordinal) && toggle.AccessibleName!.Contains(folder.DisplayName);
        })));
        check("the menu stays inside the screen above and below the row", () => ReliabilityTests.InSta(() =>
        {
            using var menu = new FolderPickerMenu(); var screen = new Rectangle(0, 0, 1920, 1040);
            Point At(Rectangle row, Size size)
            {
                typeof(FolderPickerMenu).GetField("row", Fields)!.SetValue(menu, row); typeof(FolderPickerMenu).GetField("screen", Fields)!.SetValue(menu, screen);
                return (Point)typeof(FolderPickerMenu).GetMethod("Position", Fields)!.Invoke(menu, [size])!;
            }
            var below = At(new(700, 500, 400, 40), new(310, 300)); var above = At(new(700, 960, 400, 40), new(310, 300)); var edge = At(new(1800, 500, 400, 40), new(310, 1000));
            return below.X == 700 && below.Y >= 540 && above.Y + 300 <= 960 && screen.Contains(new Rectangle(edge, new(310, 1000)));
        }));
        check("the tray menu holds only the switch, the settings and the exit until something is wrong", () => ReliabilityTests.InSta(() => PreferencesTests.WithFile(path =>
        {
            string settings = Path.Combine(Path.GetDirectoryName(path)!, "shortcut.json");
            string Lines(FolderAppContext context) => string.Join("|", ((NotifyIcon)DialogTests.Field(context, "_tray")).ContextMenuStrip!.Items.Cast<ToolStripItem>().Where(i => i.Available && i is not ToolStripSeparator).Select(i => i.Text));
            using (var context = new FolderAppContext(settings, new ReliabilityTests.EmptySource())) if (Lines(context) != "Geçiş satırını göster|Ayarlar…|Çıkış") return false;
            File.WriteAllText(path, "{bozuk");
            using var broken = new FolderAppContext(settings, new ReliabilityTests.EmptySource());
            return Lines(broken).Split('|') is [{ Length: > 20 }, "Geçiş satırını göster", "Ayarlar…", "Çıkış"] && File.ReadAllText(path) == "{bozuk";
        })));
        check("an error uses the name that the person gave to the favorite", () => DialogTests.WithContext((context, _) =>
        {
            string Name(FolderRequest? request) => (string)typeof(FolderAppContext).GetMethod("NameOf", Fields)!.Invoke(context, [request])!;
            context.RenameFavorite(@"D:\Favori", "Fatura klasörüm");
            return Name(FolderRequest.Saved(FolderOrigin.Favorite, @"D:\Favori")) == "Fatura klasörüm" && Name(FolderRequest.Saved(FolderOrigin.Recent, @"D:\Son Çınar")) == "Son Çınar" &&
                Name(FolderRequest.Explorer(Faturalar)) == "Faturalar";
        }));
        check("saved folders keep their places under the pointer when a switch reorders the recent list", () =>
        {
            FolderChoice[] Recent(params string[] paths) => [.. paths.Select(p => FolderChoice.Saved(FolderOrigin.Recent, p)!)];
            var before = Recent(@"D:\A", @"D:\B", @"D:\C"); var explorer = RowChoices.Build([Katalog], [], [], []);
            return FolderBar.KeepsPlaces(before, Recent(@"D:\B", @"D:\A", @"D:\C")) && FolderBar.KeepsPlaces(explorer, explorer) &&
                !FolderBar.KeepsPlaces(before, explorer) && !FolderBar.KeepsPlaces(explorer, RowChoices.Build([Faturalar, Katalog], [], [], []));
        });
        check("a folded group adds its lines to the menu only while it is open", () => ReliabilityTests.InSta(() =>
        {
            using var menu = new FolderPickerMenu();
            FolderLocation[] tabs = [.. Enumerable.Range(1, 12).Select(i => new FolderLocation(5, 5, $@"D:\Sekme\{i}", "Sekme " + i))];
            FolderMenu.Populate(menu, [], new PreferencesStore(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json")), null, null, _ => { }, _ => { }, 700, () => { }, tabs);
            int Lines() => menu.Items.Cast<ToolStripItem>().Count(i => i.Tag is FolderRequest);
            int before = Lines(); var more = (ToolStripMenuItem)menu.Items["MoreBackgroundTabs"]!;
            more.PerformClick(); int open = Lines(); bool inPlace = menu.Items[menu.Items.IndexOf(more) + 1].Tag is FolderRequest { Path: @"D:\Sekme\7" };
            more.PerformClick();
            return before == 6 && open == 12 && inPlace && Lines() == 6;
        }));
        check("long folders with the same name keep the folder above readable", () =>
            FolderBar.FitTwin("Kurumsal şablonlar (Ada)", "Kurumsal şablonlar", part => part.Length <= 14) == "Kurumsa… (Ada)" &&
            FolderBar.FitTwin("Teslim (A)", "Teslim", _ => true) == "Teslim (A)" && FolderBar.FitTwin("Teslim (Çok uzun üst klasör)", "Teslim", _ => false) == "Tes… (Çok uzun üst klasör)");
        check("a shortened name never ends in half an emoji", () =>
            AppTheme.Shorten("Çınar") == "Çına…" && AppTheme.Shorten("Ağaç🌲") == "Ağaç…" && AppTheme.Shorten("Ağaç🌲a") == "Ağaç🌲…" && AppTheme.Shorten("Ağaç…") == "Ağa…");
        check("a screen reader hears whether a folded group is open", () => ReliabilityTests.InSta(() =>
        {
            using var menu = new FolderPickerMenu();
            FolderLocation[] tabs = [.. Enumerable.Range(1, 12).Select(i => new FolderLocation(5, 5, $@"D:\Sekme\{i}", "Sekme " + i))];
            FolderMenu.Populate(menu, [], new PreferencesStore(Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".json")), null, null, _ => { }, _ => { }, 700, () => { }, tabs);
            var more = (ToolStripMenuItem)menu.Items["MoreBackgroundTabs"]!;
            bool closed = more.AccessibilityObject.State.HasFlag(AccessibleStates.Collapsed); more.PerformClick();
            return closed && more.AccessibilityObject.State.HasFlag(AccessibleStates.Expanded) && !more.AccessibilityObject.State.HasFlag(AccessibleStates.Collapsed);
        }));
        check("an ampersand in a favorite stays visible in the settings", () => DialogTests.WithContext((context, _) =>
        {
            context.RenameFavorite(@"D:\Favori", "R&D");
            using var window = new SettingsWindow(context);
            var labels = window.Controls.Find("Data_RowTitle", true).Concat(window.Controls.Find("Data_RowDescription", true)).OfType<Label>().ToArray();
            return labels.Any(l => l.Text == "R&D") && labels.All(l => !l.UseMnemonic);
        }));
        check("texts keep enough contrast in the light and dark colors", () => ReliabilityTests.InSta(() =>
        {
            if (SystemInformation.HighContrast) return true;
            bool before = AppTheme.Dark; int changes = 0; void Count() => changes++; AppTheme.Changed += Count;
            try
            {
                foreach (bool dark in new[] { !before, before })
                {
                    AppTheme.Use(dark);
                    if (new[] { (AppTheme.Text, AppTheme.Surface), (AppTheme.Text, AppTheme.Tint), (AppTheme.Muted, AppTheme.Surface), (AppTheme.Muted, AppTheme.Canvas), (AppTheme.Muted, AppTheme.Tint),
                        (AppTheme.Danger, AppTheme.Surface), (AppTheme.OnPrimary, AppTheme.Primary) }.Any(p => Contrast(p.Item1, p.Item2) < 4.5) || Contrast(AppTheme.ControlBorder, AppTheme.Surface) < 3) return false;
                }
                AppTheme.Use(before); return changes == 2;
            }
            finally { AppTheme.Changed -= Count; AppTheme.Use(before); }
        }));
    }

    private static double Contrast(Color a, Color b)
    {
        double Light(Color c) { double Part(byte v) { double x = v / 255d; return x <= .04045 ? x / 12.92 : Math.Pow((x + .055) / 1.055, 2.4); } return .2126 * Part(c.R) + .7152 * Part(c.G) + .0722 * Part(c.B); }
        double one = Light(a), two = Light(b); return (Math.Max(one, two) + .05) / (Math.Min(one, two) + .05);
    }
    private static RowContent Long(string? previous) => new(RowChoices.Build([Open(@"D:\2026 İlkbahar Kampanyası, onaylanan son sürüm"), Open(@"D:\Mart ayı faturaları ve makbuzlar", 2)], [], [Sablon], []), true, true, previous);
    private static Button Button(FolderBar bar, string name) => (Button)bar.Controls.Find(name, true).Single();
    private static void Apply(FolderBar bar) => typeof(FolderBar).GetMethod("ApplyArrangement", Fields)!.Invoke(bar, null);
    private static Rectangle[] Bounds(FolderBar bar) { Apply(bar); return bar.Controls.Cast<Control>().Where(c => Shown(c) && c.Name != "PreviousFolderButton").Select(c => c.Bounds).ToArray(); }
    private static void Click(Button button) => typeof(Control).GetMethod("OnClick", Fields)!.Invoke(button, [EventArgs.Empty]);
    private static bool Shown(Control control) => (bool)typeof(Control).GetMethod("GetState", Fields)!.Invoke(control, [Enum.ToObject(typeof(Control).Assembly.GetType("System.Windows.Forms.Control+States")!, 2)])!;
    private static bool WithBar(Func<FolderBar, bool> test) => ReliabilityTests.InSta(() => { using var bar = new FolderBar(); _ = bar.Handle; return test(bar); });
    private static bool InEveryLanguage(Func<bool> action) => ReliabilityTests.InSta(() =>
    {
        string previous = Localizer.Current;
        try { foreach (var language in Localizer.Languages) { Localizer.SetCurrent(language.Code); if (!action()) return false; } return true; }
        finally { Localizer.SetCurrent(previous); }
    });
}

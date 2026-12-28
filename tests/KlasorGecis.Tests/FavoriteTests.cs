using System.Reflection;
using KlasorGecis;

internal static class FavoriteTests
{
    private const string A = @"D:\A", B = @"D:\Çınar B", C = @"D:\C";

    internal static void Run(Action<string, Func<bool>> check)
    {
        check("renaming a favorite keeps its folder, its place and the other settings", () => WithStore((store, path) =>
        {
            store.SetHistory(true, out _);
            if (!store.RenameFavorite(@"d:\çınar b\", "  Faturalar 2026 ", out var error) || error is not null) return false;
            var loaded = new PreferencesStore(path).Current;
            return loaded.Version == 1 && loaded.HistoryEnabled && loaded.Favorites.Select(f => f.Path).SequenceEqual(new[] { A, B, C }) &&
                loaded.Favorites[1].DisplayName == "Faturalar 2026";
        }));
        check("a blank favorite name is refused with a message and nothing is written", () => WithStore((store, path) =>
        {
            string before = File.ReadAllText(path);
            return !store.RenameFavorite(A, " \t ", out var error) && !string.IsNullOrWhiteSpace(error) && File.ReadAllText(path) == before &&
                store.Current.Favorites[0].DisplayName == "A" && store.Error is null;
        }));
        check("a pasted name with line breaks is stored on one line", () => WithStore((store, path) =>
            store.RenameFavorite(A, "Bir\r\nİki\tÜç", out _) && new PreferencesStore(path).Current.Favorites[0].DisplayName == "Bir İki Üç"));
        check("moving a favorite changes only the stored order", () => WithStore((store, path) =>
        {
            string Order() => string.Join("|", new PreferencesStore(path).Current.Favorites.Select(f => f.DisplayName));
            return store.MoveFavorite(C, -1, out _) && Order() == "A|C|B" && store.MoveFavorite(A, 1, out _) && Order() == "C|A|B";
        }));
        check("moving past either end leaves the file untouched", () => WithStore((store, path) =>
        {
            var before = File.GetLastWriteTimeUtc(path); string text = File.ReadAllText(path);
            return store.MoveFavorite(A, -1, out var first) && store.MoveFavorite(C, 1, out var last) && store.MoveFavorite(@"D:\Yok", 1, out var missing) &&
                first is null && last is null && missing is null && File.ReadAllText(path) == text && File.GetLastWriteTimeUtc(path) == before;
        }));
        check("a locked file keeps the previous names and order", () => WithStore((store, path) =>
        {
            using var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            return !store.RenameFavorite(A, "Yeni", out var rename) && rename is not null && !store.MoveFavorite(C, -1, out var move) && move is not null &&
                store.Current.Favorites.Select(f => f.DisplayName).SequenceEqual(new[] { "A", "B", "C" });
        }));
        check("the folder menu follows the chosen names and order", () => InSta(() => WithStore((store, path) =>
        {
            store.MoveFavorite(C, -2, out _); store.RenameFavorite(C, "Önce bu", out _);
            using var menu = new ContextMenuStrip();
            FolderMenu.Populate(menu, [], store, null, null, _ => { }, _ => { }, 420);
            return menu.Items.Cast<ToolStripItem>().Where(i => i.Tag is FolderRequest).Select(i => i.AccessibleName)
                .SequenceEqual(new[] { "Önce bu, " + C, "A, " + A, "B, " + B }) && menu.Items.OfType<ToolStripMenuItem>().First().Text == "Önce bu";
        })));
        check("a chosen folder is added under its own name and a second time is explained", () => WithWindow((window, context) =>
        {
            string folder = Directory.CreateDirectory(Path.Combine(ProfilePaths.DirectoryPath, "Seçilen Çınar")).FullName;
            window.PickFolder = _ => folder;
            Click(window, "ChooseFavorite");
            var added = context.ReadSettings().Favorites[^1];
            if (added.Path != folder || added.DisplayName != "Seçilen Çınar" || Message(window) != "") return false;
            Click(window, "ChooseFavorite");
            return context.ReadSettings().Favorites.Length == 4 && Message(window).Length > 0;
        }));
        check("cancelling the folder picker changes nothing", () => WithWindow((window, context) =>
        {
            int asked = 0;
            window.PickFolder = _ => { asked++; return null; };
            Click(window, "ChooseFavorite");
            return asked == 1 && context.ReadSettings().Favorites.Length == 3 && Message(window) == "";
        }));
        check("a chosen drive root gets a readable name", () => WithWindow((window, context) =>
        {
            string root = Path.GetPathRoot(Environment.SystemDirectory) ?? "";
            window.PickFolder = _ => root;
            Click(window, "ChooseFavorite");
            return context.ReadSettings().Favorites[^1] is { } added && added.Path == root && added.DisplayName == root;
        }));
        check("the menu of a favorite moves the row, stops at the ends and keeps the keyboard on the same favorite", () => WithWindow((window, context) =>
        {
            string Order() => string.Join("|", context.ReadSettings().Favorites.Select(f => f.DisplayName));
            ToolStripMenuItem[] Commands(int index) => (ToolStripMenuItem[])typeof(SettingsWindow).GetMethod("FavoriteCommands", BindingFlags.Instance | BindingFlags.NonPublic)!
                .Invoke(window, [context.ReadSettings().Favorites[index], index, 3])!;
            if (Commands(0).Select(c => c.Text).ToArray() is not ["Yukarı taşı", "Aşağı taşı", "Adını değiştir", "Favoriden kaldır"]) return false;
            if (Commands(0) is not [{ Enabled: false }, { Enabled: true }, _, _] || Commands(2) is not [{ Enabled: true }, { Enabled: false }, _, _]) return false;
            var old = window.Controls.Find("FavoriteMenu", true)[1];
            Commands(1)[0].PerformClick();
            if (Order() != "B|A|C" || !old.IsDisposed || window.ActiveControl != window.Controls.Find("FavoriteMenu", true)[0]) return false;
            Commands(0)[3].PerformClick();
            return Order() == "A|C" && window.Controls.Find("FavoriteMenu", true).Length == 2;
        }));
        check("favorite names stay readable beside their button in the smallest window", () => WithWindow((window, _) =>
        {
            window.Size = window.MinimumSize; window.PerformLayout();
            var buttons = window.Controls.Find("FavoriteMenu", true);
            var names = window.Controls.Find("Data_RowDescription", true);
            return buttons.Length == 3 && buttons.All(b => b.Width == b.Height) && names.Length == 3 && names.All(l => l.Width >= 120);
        }));
        check("each favorite button names its folder for screen readers", () => WithWindow((window, _) =>
            window.Controls.Find("FavoriteMenu", true).Select(b => b.AccessibleName ?? "").ToArray() is { Length: 3 } names &&
                names[0].Contains('A') && names.Distinct().Count() == 3));
        check("the name dialog keeps the text and shows the reason when saving fails", () => InSta(() =>
        {
            var tried = new List<string>(); string? answer = "Neden";
            using var dialog = new RenameFavoriteDialog(new(B, "Eski ad"), name => { tried.Add(name); return answer; });
            if (dialog.Controls.Find("FavoriteName", true).SingleOrDefault() is not TextBox entry || entry.Text != "Eski ad" || dialog.AcceptButton is not Button { Name: "SaveFavoriteName" }) return false;
            entry.Text = "Yeni ad";
            var save = dialog.Controls.Find("SaveFavoriteName", true).OfType<Button>().Single();
            Invoke(save);
            if (dialog.DialogResult == DialogResult.OK || entry.Text != "Yeni ad" || !dialog.Controls.OfType<Label>().Any(l => l.Text == "Neden")) return false;
            answer = null; Invoke(save);
            return dialog.DialogResult == DialogResult.OK && tried.SequenceEqual(new[] { "Yeni ad", "Yeni ad" });
        }));
    }

    private static bool WithStore(Func<PreferencesStore, string, bool> test) => PreferencesTests.WithFile(path => test(Seed(path), path));
    private static PreferencesStore Seed(string path)
    {
        var store = new PreferencesStore(path);
        store.AddFavorite(A, "A", out _); store.AddFavorite(B, "B", out _); store.AddFavorite(C, "C", out _);
        return store;
    }
    private static bool WithWindow(Func<SettingsWindow, FolderAppContext, bool> test) => InSta(() => WithStore((_, path) =>
    {
        using var context = new FolderAppContext(Path.Combine(Path.GetDirectoryName(path)!, "shortcut.json"), new ReliabilityTests.EmptySource());
        using var window = new SettingsWindow(context);
        return test(window, context);
    }));
    private static string Message(SettingsWindow window) => window.Controls.Find("SettingsError", true).Single().Text;
    private static void Click(SettingsWindow window, string name) => Invoke(window.Controls.Find(name, true).OfType<Button>().FirstOrDefault() ?? throw new Exception(name + " button is missing"));
    // PerformClick needs a visible window; the tests never show one.
    private static void Invoke(Button button) => typeof(Control).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(button, [EventArgs.Empty]);
    private static T InSta<T>(Func<T> action) => ReliabilityTests.InSta(action);
}

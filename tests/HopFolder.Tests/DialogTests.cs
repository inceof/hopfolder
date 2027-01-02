using System.Reflection;
using System.Runtime.InteropServices;
using HopFolder;

internal static class DialogTests
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;
    private const string Before = @"D:\Çınar\Önce", After = @"D:\Çınar\Sonra";

    internal static void Run(Action<string, Func<bool>> check)
    {
        Previous(check);
        FolderPickers(check);
        BackgroundTabs(check);
        Named(check);
        SlowDialogs(check);
    }

    private static void Named(Action<string, Func<bool>> check)
    {
        check("a folder that a dialog shows by name only is recognized", () => WithDialog(dialog =>
        {
            string documents = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            NamedFolders.Load();
            var target = DialogTarget.Detect(dialog.Handle)!;
            foreach (string path in new[] { documents, desktop })
            {
                dialog.Folder = ShellName(path);
                if (!string.Equals(target.CurrentFolder(), path, StringComparison.OrdinalIgnoreCase)) return false;
            }
            dialog.Folder = "Kitaplıklar\\" + ShellName(documents); if (target.CurrentFolder() is not null) return false;
            dialog.Folder = "Çınar Ağı"; if (target.CurrentFolder() is not null) return false;
            dialog.Folder = After; return target.CurrentFolder() == After;
        }));
        check("a name shared by two folders is not guessed", () =>
        {
            (string, string)[] all = [("Belgeler", Before), ("Belgeler", After), ("Müzikler", After), ("Müzikler", After.ToLowerInvariant())];
            return NamedFolders.Find("Belgeler", all) is null && NamedFolders.Find("Müzikler", all) == After && NamedFolders.Find("belgeler", all) is null && NamedFolders.Find("", all) is null;
        });
        check("a filename box taken off for a moment is not a closed dialog, a destroyed one is", () => WithDialog(dialog =>
        {
            nint name = dialog.Add("Edit", dialog.Handle, 1148);
            var target = DialogTarget.Detect(dialog.Handle)!;
            if (target.FilenameEdit != name || !target.IsCurrent(false)) return false;
            SetParent(name, 0); if (target.IsCurrent(false) || !target.IsRearranging(false)) return false;
            SetParent(name, dialog.Handle); if (!target.IsCurrent(false)) return false;
            DestroyWindow(name); return !target.IsCurrent(false) && !target.IsRearranging(false);
        }));
    }
    private static void SlowDialogs(Action<string, Func<bool>> check)
    {
        check("a dialog that is busy after the switch has not changed its filename or file type", () => WithSlowDialog((dialog, target) =>
        {
            dialog.Post(() => Thread.Sleep(900));
            return Wait(DialogNavigator.KeptAsync(target, "rapor-Çınar", 1, default)) == (true, true);
        }));
        check("a filename or file type that really changed is still reported at once", () => WithSlowDialog((dialog, target) =>
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            return Wait(DialogNavigator.KeptAsync(target, "başka", 1, default)) == (false, true) &&
                Wait(DialogNavigator.KeptAsync(target, "rapor-Çınar", 0, default)) == (true, false) && watch.ElapsedMilliseconds < 1000;
        }));
        check("a dialog that needs three seconds to open the folder is waited for", () => WithSlowDialog((dialog, target) =>
        {
            _ = Task.Delay(3000).ContinueWith(_ => dialog.Folder = Before);
            return Wait(DialogNavigator.ReachedAsync(target, Before, () => true, default)) == (true, Before);
        }));
        check("the longer wait for a slow dialog ends when the person does something else", () => WithSlowDialog((_, target) =>
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            return Wait(DialogNavigator.ReachedAsync(target, Before, () => false, default)) == (false, After) && watch.ElapsedMilliseconds < 3000;
        }));
    }
    private static T Wait<T>(Task<T> task) => task.WaitAsync(TimeSpan.FromSeconds(15)).GetAwaiter().GetResult();

    /// <summary>A dialog on its own thread, as in another program: it can be busy while the app asks it something.</summary>
    private static bool WithSlowDialog(Func<FakeDialog, DialogTarget, bool> test)
    {
        FakeDialog? dialog = null; DialogTarget? target = null; Exception? error = null;
        using var ready = new ManualResetEventSlim();
        var thread = new Thread(() =>
        {
            try
            {
                using var window = new FakeDialog(After); using var invoker = new Control(); _ = invoker.Handle;
                Native.SetText(window.Add("Edit", window.Handle, 1148), "rapor-Çınar");
                nint types = window.Add("ComboBox", window.Handle, 1136);
                foreach (string type in new[] { "Metin", "Tümü" }) SendText(types, 0x143, 0, type);
                Native.SendMessageTimeout(types, 0x14E, 1, 0, 2, 250, out _);
                window.Post = action => invoker.BeginInvoke(action);
                target = DialogTarget.Detect(window.Handle); dialog = window; ready.Set();
                Application.Run();
            }
            catch (Exception e) { error = e; ready.Set(); }
        }) { IsBackground = true };
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); ready.Wait();
        if (error is not null) throw new Exception("The slow dialog could not be built", error);
        try { return test(dialog!, target!); }
        finally { dialog!.Post(Application.ExitThread); thread.Join(5000); }
    }
    [DllImport("user32.dll", EntryPoint = "SendMessageW", CharSet = CharSet.Unicode)] private static extern nint SendText(nint window, uint message, nint first, string text);

    private static string ShellName(string path) { var info = new FILEINFO(); SHGetFileInfo(path, 0, ref info, Marshal.SizeOf<FILEINFO>(), 0x200); return info.Name; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct FILEINFO
    {
        public nint Icon; public int Index; public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string Type;
    }
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern nint SHGetFileInfo(string path, uint attributes, ref FILEINFO info, int size, uint flags);
    [DllImport("user32.dll")] private static extern nint SetParent(nint window, nint parent);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint window);

    private static void BackgroundTabs(Action<string, Func<bool>> check)
    {
        FolderLocation open = new(11, 1, @"D:\Çınar", "Çınar"), second = new(22, 1, @"D:\B", "B"),
            tab = new(11, 1, @"D:\Arka Ş", "Arka Ş"), other = new(22, 1, @"D:\Diğer", "Diğer");
        check("a background tab is listed once and never repeats an open folder", () =>
            SourceSelection.OtherTabs([tab, new(11, 1, @"d:\b", "b"), other, new(22, 1, @"D:\ARKA Ş", "ARKA Ş")], [open, second]).SequenceEqual([tab, other]));
        check("background tabs follow the open folders in one list and carry only their names", () => WithMenu([open, second], [tab, other], null, (menu, _) =>
        {
            var rows = Folders(menu);
            return rows.Select(i => ((FolderRequest)i.Tag!).Path).SequenceEqual([open.Path, second.Path, tab.Path, other.Path]) &&
                rows.Select(i => i.Text).SequenceEqual(["Çınar", "B", "Arka Ş", "Diğer"]) && rows.All(i => i.Height == rows[0].Height) &&
                rows.All(i => i.ToolTipText == ((FolderRequest)i.Tag!).Path) && rows[1].Tag is FolderRequest { Origin: FolderOrigin.OpenExplorer } && rows[2].Tag is FolderRequest { Origin: FolderOrigin.ExplorerTab };
        }));
        check("choosing a background tab asks for exactly its folder", () => WithMenu([open], [tab], open, (menu, chosen) =>
        {
            var row = menu.Items.OfType<ToolStripMenuItem>().Single(i => i.Tag is FolderRequest { Origin: FolderOrigin.ExplorerTab });
            row.PerformClick();
            return !row.Checked && chosen() is { Origin: FolderOrigin.ExplorerTab, ExplorerSource: null } request && request.Path == tab.Path;
        }));
        check("many background tabs do not fill the menu and all stay reachable", () =>
        {
            FolderLocation[] many(int count) => Enumerable.Range(0, count).Select(i => new FolderLocation(11, 1, @"D:\Sekme\" + i, "Sekme " + i)).ToArray();
            return WithMenu([open], many(20), null, (menu, chosen) =>
            {
                if (menu.Items["MoreBackgroundTabs"] is not ToolStripMenuItem { Available: true, Text: "14 sekme daha" } more || Tabs(menu) != 6) return false;
                more.PerformClick(); if (Tabs(menu) != 20) return false;
                Folders(menu)[^1].PerformClick();
                if (chosen() is not { Origin: FolderOrigin.ExplorerTab, Path: @"D:\Sekme\19" }) return false;
                more.PerformClick(); return Tabs(menu) == 6;
            }) && WithMenu([open], many(7), null, (menu, _) => menu.Items["MoreBackgroundTabs"] is null && Tabs(menu) == 7);
        });
        check("the opened menu lists the tabs from the last complete read", () => ReliabilityTests.InSta(() => PreferencesTests.WithFile(path =>
        {
            using var window = new ReliabilityTests.NativeWindowProbe("Static"); ShowWindow(window.Handle, 4);
            Native.GetWindowThreadProcessId(window.Handle, out uint pid);
            using var context = new FolderAppContext(Path.Combine(Path.GetDirectoryName(path)!, "shortcut.json"),
                new TabSource(new(window.Handle, pid, open.Path, "Çınar"), new(window.Handle, pid, tab.Path, "Arka Ş")));
            typeof(FolderAppContext).GetMethod("RefreshSources", Fields)!.Invoke(context, [true]);
            using var menu = new ContextMenuStrip();
            typeof(FolderAppContext).GetMethod("PopulateMenu", Fields)!.Invoke(context, [menu, null, 420, new Action<FolderRequest>(_ => { })]);
            return menu.Items.Cast<ToolStripItem>().Count(i => i.Tag is FolderRequest { Origin: FolderOrigin.OpenExplorer }) == 1 &&
                menu.Items.Cast<ToolStripItem>().Single(i => i.Tag is FolderRequest { Origin: FolderOrigin.ExplorerTab }).ToolTipText == tab.Path;
        })));
    }
    private static ToolStripItem[] Folders(ToolStrip menu) => menu.Items.Cast<ToolStripItem>().Where(i => i.Available && i.Tag is FolderRequest).ToArray();
    private static int Tabs(ToolStrip menu) => Folders(menu).Count(i => i.Tag is FolderRequest { Origin: FolderOrigin.ExplorerTab });
    private static bool WithMenu(IReadOnlyList<FolderLocation> open, IReadOnlyList<FolderLocation> tabs, FolderLocation? selected,
        Func<ContextMenuStrip, Func<FolderRequest?>, bool> test) => ReliabilityTests.InSta(() => PreferencesTests.WithFile(path =>
    {
        using var menu = new ContextMenuStrip(); FolderRequest? chosen = null;
        FolderMenu.Populate(menu, open, new PreferencesStore(path), null, selected, request => chosen = request, _ => { }, 420, tabs: tabs);
        return test(menu, () => chosen);
    }));
    private sealed class TabSource(FolderLocation open, FolderLocation tab) : IExplorerSource
    {
        public Task<IReadOnlyList<FolderLocation>> GetFoldersAsync(CancellationToken token) => Task.FromResult<IReadOnlyList<FolderLocation>>([open]);
        public Task<IReadOnlyList<FolderLocation>> GetFreshFoldersAsync(CancellationToken token) => GetFoldersAsync(token);
        public IReadOnlyList<FolderLocation> BackgroundTabs => [tab];
        public void Dispose() { }
    }

    private static void FolderPickers(Action<string, Func<bool>> check)
    {
        check("a folder picker is recognized by its own folder box", () => WithDialog(dialog =>
        {
            nint box = dialog.Add("Edit", dialog.Handle, 1152);
            return DialogTarget.Detect(dialog.Handle) is { FilenameEdit: 0, FilterCombo: 0 } target && target.FolderEdit == box;
        }));
        check("a half-built open or save dialog is not mistaken for a folder picker", () => WithDialog(dialog =>
        {
            if (DialogTarget.Detect(dialog.Handle) is not { FolderEdit: 0 }) return false;
            // An edit with the same number elsewhere, or next to a file type list, proves nothing.
            dialog.Add("Edit", dialog.Add("Static", dialog.Handle), 1152);
            if (DialogTarget.Detect(dialog.Handle) is not { FolderEdit: 0 }) return false;
            dialog.Add("Edit", dialog.Handle, 1152); dialog.Add("ComboBox", dialog.Handle, 1136);
            return DialogTarget.Detect(dialog.Handle) is { FolderEdit: 0 };
        }));
        check("a filename box always wins over a folder box", () => WithDialog(dialog =>
        {
            dialog.Add("Edit", dialog.Handle, 1152); nint name = dialog.Add("Edit", dialog.Handle, 1148);
            return DialogTarget.Detect(dialog.Handle) is { FolderEdit: 0 } target && target.FilenameEdit == name;
        }));
        check("text typed by the person is told apart from text written by the dialog", () => WithDialog(dialog =>
        {
            nint box = dialog.Add("Edit", dialog.Handle, 1152);
            Native.SetText(box, "Klasör"); if (DialogInteraction.HasTypedText(box)) return false;
            Native.SendMessageTimeout(box, 0x102, 'x', 0, 2, 200, out _); if (!DialogInteraction.HasTypedText(box)) return false;
            Native.SetText(box, "Başka"); return !DialogInteraction.HasTypedText(box);
        }));
    }
    private static bool WithDialog(Func<FakeDialog, bool> test) => ReliabilityTests.InSta(() => { using var dialog = new FakeDialog(After); return test(dialog); });

    private static void Previous(Action<string, Func<bool>> check)
    {
        DialogTarget dialog = new(11, 1, 2, 3, 4, 5, 6), other = dialog with { Handle = 12 }, reused = dialog with { ProcessCreated = 9 };
        check("after a switch the folder before it is offered in the same dialog only", () =>
        {
            var previous = new PreviousFolder();
            if (previous.For(dialog, After) is not null) return false;
            previous.Remember(dialog, Before, After);
            return previous.For(dialog, After) == Before && previous.For(dialog, null) == Before &&
                previous.For(other, After) is null && previous.For(reused, After) is null && previous.For(null, null) is null;
        });
        check("going back is not offered while the dialog already shows that folder", () =>
        {
            var previous = new PreviousFolder(); previous.Remember(dialog, Before, After);
            return previous.For(dialog, Before.Replace("D:", "d:")) is null && previous.For(dialog, @"D:\Başka") == Before;
        });
        check("going back offers the folder that was left", () =>
        {
            var previous = new PreviousFolder(); previous.Remember(dialog, Before, After); previous.Remember(dialog, After, Before);
            return previous.For(dialog, Before) == After;
        });
        check("a virtual earlier location is not offered and an unchanged one keeps the earlier offer", () =>
        {
            var previous = new PreviousFolder(); previous.Remember(dialog, Before, After); previous.Remember(dialog, After, After);
            if (previous.For(dialog, After) != Before) return false;
            previous.Remember(dialog, null, After); return previous.For(dialog, After) is null;
        });
        check("a closed dialog is forgotten", () =>
        {
            var previous = new PreviousFolder(); previous.Remember(dialog, Before, After);
            previous.Forget(12); if (previous.For(dialog, After) != Before) return false;
            previous.Forget(11); return previous.For(dialog, After) is null;
        });
        check("a previous folder request accepts only file system folders", () =>
            FolderRequest.Saved(FolderOrigin.Previous, Before) is { Origin: FolderOrigin.Previous, Path: Before, ExplorerSource: null } &&
            FolderRequest.Saved(FolderOrigin.Previous, "shell:Downloads") is null);
        check("the row shows a back button that names the folder and disappears with it", () => WithBar((bar, back) =>
        {
            if (Shown(back)) return false;
            bar.SetContent(Row(Before));
            if (!Shown(back) || !back.AccessibleName!.Contains(Before) || back.Text != "Geri dön") return false;
            bar.SetContent(Row(null)); return !Shown(back);
        }));
        check("the back button is unavailable while a switch is running", () => WithBar((bar, back) =>
        {
            bar.SetContent(Row(Before)); bar.SetStatus("Klasöre geçiliyor…", false);
            if (back.Enabled) return false;
            bar.SetStatus("Hata", true); return back.Enabled;
        }));
        check("the second click of a double click on the row does not go back", () => WithBar((bar, back) =>
        {
            int asked = 0; bar.BackRequested += () => asked++;
            var click = typeof(Control).GetMethod("OnClick", Fields)!;
            bar.SetContent(Row(Before));
            click.Invoke(back, [EventArgs.Empty]); if (asked != 0) return false;
            Thread.Sleep(SystemInformation.DoubleClickTime + 60);
            bar.SetContent(Row(Before)); click.Invoke(back, [EventArgs.Empty]); return asked == 1;
        }));
        check("the row offers the way back in the switched dialog and drops it elsewhere", () => WithContext((context, dialog) =>
        {
            var target = DialogTarget.Detect(dialog.Handle)!;
            ((PreviousFolder)Field(context, "_previous")).Remember(target, Before, After);
            dialog.Folder = After; Reconcile(context);
            var back = Back((FolderBar)Field(context, "_bar"));
            if (!Shown(back)) return false;
            dialog.Folder = Before; Reconcile(context);
            if (Shown(back)) return false;
            dialog.Folder = After; Reconcile(context);
            if (!Shown(back)) return false;
            using var next = new FakeDialog(After);
            Foreground(context, next.Handle); Reconcile(context);
            return !Shown(back);
        }));
        check("the folder picker opened by the settings window is not treated as another program's dialog", () => WithContext((context, dialog) =>
        {
            using var window = new SettingsWindow(context); nint owner = window.Handle;
            typeof(FolderAppContext).GetField("_settingsWindow", Fields)!.SetValue(context, window);
            Reconcile(context);
            if (Field(context, "_target") is null) return false;
            SetOwner(dialog.Handle, -8, owner); Reconcile(context);
            bool ignored = typeof(FolderAppContext).GetField("_target", Fields)!.GetValue(context) is null && !((FolderBar)Field(context, "_bar")).Visible;
            SetOwner(dialog.Handle, -8, 0); return ignored;
        }));
    }

    internal static object Field(FolderAppContext context, string name) => typeof(FolderAppContext).GetField(name, Fields)!.GetValue(context)!;
    internal static void Reconcile(FolderAppContext context) => typeof(FolderAppContext).GetMethod("Reconcile", Fields)!.Invoke(context, null);
    private static void Foreground(FolderAppContext context, nint window) =>
        typeof(FolderAppContext).GetField("_foregroundWindow", Fields)!.SetValue(context, new Func<nint>(() => window));
    private static Button Back(FolderBar bar) => bar.Controls.Find("PreviousFolderButton", true).OfType<Button>().SingleOrDefault() ?? throw new Exception("The back button is missing");
    // Visible is false for every child of a hidden form; this reads the child's own state.
    private static bool Shown(Control control) => (bool)typeof(Control).GetMethod("GetState", Fields)!.Invoke(control, [Enum.ToObject(typeof(Control).Assembly.GetType("System.Windows.Forms.Control+States")!, 2)])!;

    private static RowContent Row(string? previous) => new(RowChoices.Build([new(1, 1, After, "Sonra")], [], [], []), true, true, previous);
    private static bool WithBar(Func<FolderBar, Button, bool> test) => ReliabilityTests.InSta(() =>
    {
        using var bar = new FolderBar(); _ = bar.Handle;
        bar.SetContent(Row(null));
        return test(bar, Back(bar));
    });

    internal static bool WithContext(Func<FolderAppContext, FakeDialog, bool> test) => ReliabilityTests.InSta(() => PreferencesTests.WithFile(path =>
    {
        new PreferencesStore(path).AddFavorite(@"D:\Favori", "Favori", out _);
        using var context = new FolderAppContext(Path.Combine(Path.GetDirectoryName(path)!, "shortcut.json"), new ReliabilityTests.EmptySource());
        using var dialog = new FakeDialog(After);
        // The test never takes the person's real foreground window.
        Foreground(context, dialog.Handle);
        return test(context, dialog);
    }));

    /// <summary>The parts that identify a file dialog, without opening a real one.</summary>
    internal sealed class FakeDialog : IDisposable
    {
        private readonly List<ReliabilityTests.NativeWindowProbe> parts = [];
        private readonly nint location;
        internal nint Handle => parts[0].Handle;
        internal Action<Action> Post { get; set; } = action => action();
        internal string Folder { set => Native.SetText(location, "Adres: " + value); }
        internal FakeDialog(string folder)
        {
            parts.Add(new("#32770"));
            Add("SHELLDLL_DefView", Handle, register: true);
            location = Add("ToolbarWindow32", Add("Address Band Root", Handle, register: true), register: true);
            Folder = folder; ShowWindow(Handle, 4);
        }
        internal nint Add(string className, nint parent, int id = 0, bool register = false)
        {
            parts.Add(new(className, parent, id, register)); return parts[^1].Handle;
        }
        public void Dispose() => parts[0].Dispose();
    }
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint window, int command);
    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern nint SetOwner(nint window, int index, nint owner);
}

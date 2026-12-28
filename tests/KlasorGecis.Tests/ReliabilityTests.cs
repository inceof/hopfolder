using System.Drawing;
using System.Reflection;
using System.Runtime.InteropServices;
using KlasorGecis;

internal static class ReliabilityTests
{
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.NonPublic;

    internal static void Run(Action<string, Func<bool>> check)
    {
        check("folder bar uses its own monitor scale for a dialog that reports 96 DPI", () =>
        {
            // A DPI-unaware dialog on a 150% monitor reports 96; the row itself is painted at 144.
            var placed = new List<Rectangle>();
            CoreRules.AttachBar(new(100, 100, 1000, 700), new(0, 0, 2560, 1400), () => 144, (_, limit) => (limit, limit), placed.Add);
            return placed.Count == 1 && placed[0].Size == new Size(750, 60);
        });
        check("folder bar is resized once after moving to a monitor with another scale", () =>
        {
            var placed = new List<Rectangle>();
            CoreRules.AttachBar(new(2000, 100, 1000, 700), new(1920, 0, 2560, 1400), () => placed.Count == 0 ? 96 : 144, (_, limit) => (limit, limit), placed.Add);
            return placed.Count == 2 && placed[0].Size == new Size(500, 40) && placed[1].Size == new Size(750, 60);
        });
        check("a control appearing in the unrecognized foreground dialog updates the row at once", () => WithDialogEvent((context, dialog, child) =>
            Queues(context, 0x8002, child) && Queues(context, 0x8002, dialog)));
        check("unrelated or partial show events do not start another dialog scan", () => WithDialogEvent((context, dialog, child) =>
        {
            using var other = new NativeWindowProbe("#32770");
            return !Queues(context, 0x8002, other.Handle) && !Queues(context, 0x8003, child) && !Queues(context, 0x8002, child, objectId: -4);
        }));
        check("show events in a foreground window that is not a dialog are ignored", () => WithDialogEvent((context, dialog, child) =>
            !Queues(context, 0x8002, child), className: "Static"));
        SourceReads(check);
        Availability(check);
        Messages(check);
    }

    private static void Availability(Action<string, Func<bool>> check)
    {
        check("an unresponsive network folder does not block a local folder", () =>
        {
            using var release = new ManualResetEventSlim();
            int calls = 0;
            using var checker = new FolderAvailability(path =>
            {
                Interlocked.Increment(ref calls);
                if (path.StartsWith(@"\\")) release.Wait();
                return FolderAvailabilityStatus.Directory;
            }, path => !path.StartsWith(@"\\"));
            FolderAvailabilityStatus Ask(string path) => checker.CheckAsync(path, CancellationToken.None).GetAwaiter().GetResult();
            try
            {
                return Ask(@"\\sunucu\Çınar") == FolderAvailabilityStatus.TimedOut && Ask(@"D:\Yerel") == FolderAvailabilityStatus.Directory &&
                    Ask(@"\\sunucu\Başka") == FolderAvailabilityStatus.Busy && Ask(@"D:\Yerel 2") == FolderAvailabilityStatus.Directory &&
                    calls == 3 && checker.MaximumConcurrentChecks == 2;
            }
            finally { release.Set(); }
        });
        check("mapped network, substituted and optical letters are not local disks", () =>
            FolderAvailability.IsDiskVolume(@"\Device\HarddiskVolume3") && !FolderAvailability.IsDiskVolume(null) &&
            !FolderAvailability.IsDiskVolume(@"\Device\LanmanRedirector\;Z:0000000000012345\sunucu\paylaşım") &&
            !FolderAvailability.IsDiskVolume(@"\??\UNC\sunucu\paylaşım") && !FolderAvailability.IsDiskVolume(@"\Device\CdRom0"));
        check("only a letter mapped to a disk volume counts as local", () =>
        {
            var used = Environment.GetLogicalDrives().Select(d => char.ToUpperInvariant(d[0])).ToHashSet();
            char free = Enumerable.Range('A', 26).Select(i => (char)i).Last(c => !used.Contains(c));
            return FolderAvailability.IsLocalDisk(Path.GetPathRoot(Environment.SystemDirectory)! + "Çınar") &&
                !FolderAvailability.IsLocalDisk(@"\\sunucu\paylaşım") && !FolderAvailability.IsLocalDisk(free + @":\Yok");
        });
        check("each failed folder check names the matching cause", () =>
            FolderAvailability.Describe(FolderAvailabilityStatus.NotDirectory, "Çınar") == "Çınar bulunamadı" &&
            FolderAvailability.Describe(FolderAvailabilityStatus.AccessDenied, "Çınar") == "Çınar klasörünü açma izniniz yok" &&
            FolderAvailability.Describe(FolderAvailabilityStatus.TimedOut, "Çınar") == "Çınar yanıt vermiyor" &&
            FolderAvailability.Describe(FolderAvailabilityStatus.Busy, "Çınar").StartsWith("Önceki konum hâlâ yanıt vermiyor"));
        check("each failed folder check explains its own cause in every language", () =>
        {
            FolderAvailabilityStatus[] failures = [FolderAvailabilityStatus.NotDirectory, FolderAvailabilityStatus.AccessDenied,
                FolderAvailabilityStatus.Unavailable, FolderAvailabilityStatus.TimedOut, FolderAvailabilityStatus.Busy];
            string previous = Localizer.Current;
            try
            {
                var all = new List<string>();
                foreach (var language in Localizer.Languages) { Localizer.SetCurrent(language.Code); all.AddRange(failures.Select(status => FolderAvailability.Describe(status, "Çınar"))); }
                return all.Distinct().Count() == failures.Length * Localizer.Languages.Length;
            }
            finally { Localizer.SetCurrent(previous); }
        });
    }

    private static void Messages(Action<string, Func<bool>> check)
    {
        check("a manual switch to the current folder reports it and an automatic one stays silent", () =>
        {
            var already = new NavigationResult(true, "already-there", "Zaten bu klasördesiniz.", @"D:\Çınar");
            return FolderAppContext.Outcome(already, automatic: false) == "Zaten bu klasördesiniz." &&
                FolderAppContext.Outcome(already, automatic: true) is null &&
                FolderAppContext.Outcome(new(true, "ok", "Tamam"), false) is null &&
                FolderAppContext.Outcome(new(true, "ok", "Odak", Interaction: InteractionRestore.Skipped), false) == "Odak" &&
                FolderAppContext.Outcome(new(false, "x", "Hata"), true) == "Hata";
        });
        check("a brief notice removes itself but never a newer message", () => InSta(() =>
        {
            using var bar = new FolderBar();
            _ = bar.Handle;
            var status = typeof(FolderBar).GetField("_status", Fields)!;
            var timer = (System.Windows.Forms.Timer?)typeof(FolderBar).GetField("_notice", Fields)?.GetValue(bar);
            if (timer is null || timer.Interval is < 1500 or > 5000) return false;
            timer.Interval = 60;
            bar.ShowNotice("Kısa bilgi");
            if ((string?)status.GetValue(bar) != "Kısa bilgi" || !timer.Enabled) return false;
            Pump(300);
            if (status.GetValue(bar) is not null) return false;
            bar.ShowNotice("Kısa bilgi"); bar.SetStatus("Kalıcı hata", true);
            Pump(300);
            return (string?)status.GetValue(bar) == "Kalıcı hata" && !timer.Enabled;
        }));
        check("a logged error names its cause and step without message text or folder names", () =>
        {
            string line = LogAdded(() =>
            {
                try { FailInside(); } catch (Exception e) { Diagnostics.WriteError("deneme", "adim", e); }
            }).Single();
            return line.Contains(" deneme step=adim; type=InvalidOperationException; hresult=0x80131509") &&
                line.Contains("inner=COMException/0x800706BA") && line.Contains("at=ReliabilityTests.FailInside") &&
                !line.Contains("Gizli") && !line.Contains("Çınar");
        });
        check("an asynchronous error names the original method", () => LogAdded(() =>
        {
            try { FailLater().GetAwaiter().GetResult(); } catch (Exception e) { Diagnostics.WriteError("deneme", "adim", e); }
        }).Single().Contains("at=ReliabilityTests.FailLater"));
        check("consecutive identical errors are counted instead of filling the log", () =>
        {
            var lines = LogAdded(() =>
            {
                for (int i = 0; i < 5; i++) Diagnostics.WriteError("deneme", "adim", new IOException("Gizli " + i));
                Diagnostics.WriteError("deneme", "baska", new IOException());
                Diagnostics.Write("navigation", "ok; trigger=manual"); Diagnostics.Write("navigation", "ok; trigger=manual");
            });
            return lines.Length == 5 && lines[1].EndsWith(" repeated action=deneme; times=4") && lines[2].Contains("step=baska") &&
                lines[3].EndsWith(" navigation ok; trigger=manual") && lines[4].EndsWith(" navigation ok; trigger=manual");
        });
        check("a failed Windows operation records its native error number", () => LogAdded(() =>
            Diagnostics.WriteError("deneme", "adim", new System.ComponentModel.Win32Exception(5, "Gizli"))).Single() is { } line &&
            line.Contains("type=Win32Exception; ") && line.Contains("; native=5") && !line.Contains("Gizli"));
        check("pending repetitions are written before the person opens the log", () =>
        {
            var lines = LogAdded(() =>
            {
                for (int i = 0; i < 3; i++) Diagnostics.WriteError("deneme", "adim", new IOException());
                Diagnostics.Flush(); Diagnostics.Flush();
            });
            return lines.Length == 2 && lines[1].EndsWith(" repeated action=deneme; times=2");
        });
        check("an error that could not be written is not treated as a repetition", () => LogAdded(() =>
        {
            using (new FileStream(Diagnostics.LogPath, FileMode.Open, FileAccess.Read, FileShare.Read))
                Diagnostics.WriteError("deneme", "kilitli", new IOException());
            Diagnostics.WriteError("deneme", "kilitli", new IOException());
        }).Single().Contains("step=kilitli; type=IOException"));
        check("a dialog recognized while being built gains its filename control", () => WithDialogEvent((context, dialog, child) =>
        {
            using var view = new NativeWindowProbe("SHELLDLL_DefView", dialog, register: true);
            using var address = new NativeWindowProbe("Address Band Root", dialog, register: true);
            ShowWindow(dialog, 4);
            var early = DialogTarget.Detect(dialog);
            if (early is null || early.FilenameEdit != 0) return false;
            var target = typeof(FolderAppContext).GetField("_target", Fields)!;
            target.SetValue(context, early);
            using var filename = new NativeWindowProbe("Edit", dialog, id: 1148);
            typeof(FolderAppContext).GetMethod("CompleteTarget", Fields)!.Invoke(context, null);
            return ((DialogTarget)target.GetValue(context)!).FilenameEdit == filename.Handle;
        }));
    }

    private static void FailInside()
    {
        try { throw new COMException(@"D:\Gizli\Çınar.txt", unchecked((int)0x800706BA)); }
        catch (Exception e) { throw new InvalidOperationException(@"D:\Gizli\Çınar", e); }
    }
    private static async Task FailLater() { await Task.Yield(); throw new IOException("Gizli"); }

    private static string[] LogAdded(Action action)
    {
        // Separate this test's lines from a repetition left by an earlier one.
        Diagnostics.Write("test-boundary", "");
        int before = File.ReadAllLines(Diagnostics.LogPath).Length;
        action();
        return File.ReadAllLines(Diagnostics.LogPath)[before..];
    }

    private static void Pump(int milliseconds)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        do { Application.DoEvents(); Thread.Sleep(5); } while (clock.ElapsedMilliseconds < milliseconds);
    }

    private static void SourceReads(Action<string, Func<bool>> check)
    {
        FolderLocation a = new(11, 1, @"D:\Çınar A", "Çınar A"), b = new(22, 1, @"D:\B", "B"), changed = new(11, 1, @"D:\Yeni", "Yeni");
        check("navigation reads only the preferred Explorer window", () =>
        {
            var reads = new List<int>();
            var found = ExplorerSource.SelectFirst<FolderLocation>([22, 11], [11, 22, 11, 33], i => { reads.Add(i); return b; }, _ => true);
            return found == b && reads.SequenceEqual([1]);
        });
        check("every tab of the preferred window is still inspected", () =>
        {
            var reads = new List<int>();
            var found = ExplorerSource.SelectFirst<FolderLocation>([11], [11, 22, 11], i => { reads.Add(i); return i == 0 ? null : a; }, _ => true);
            return found == a && reads.SequenceEqual([0, 2]);
        });
        check("an ambiguous or virtual preferred window falls through to the next window", () =>
            ExplorerSource.SelectFirst<FolderLocation>([11, 22], [11, 11, 22], i => i switch { 0 => a, 1 => changed, _ => b }, _ => true) == b &&
            ExplorerSource.SelectFirst<FolderLocation>([11, 22], [11, 22], i => i == 0 ? null : b, _ => true) == b);
        check("a preferred window that changed during its read never yields another window", () =>
            ExplorerSource.SelectFirst<FolderLocation>([11, 22], [11, 22], i => i == 0 ? a : b, f => f != a) is null &&
            ExplorerSource.SelectFirst<FolderLocation>([11, 22], [11, 22], i => i == 0 ? a : b, _ => true) == a);
        check("preferred windows follow the most recent visit", () =>
            SourceSelection.PreferredWindows(new Dictionary<nint, (long, long)> { [11] = (-1, 0), [22] = (7, 0), [33] = (3, 0) }).SequenceEqual([(nint)22, 33, 11]));
        check("a single fresh folder updates the known list without dropping other windows", () =>
            SourceSelection.Merge([a, b], changed).SequenceEqual([changed, b]) && SourceSelection.Merge([b], a).SequenceEqual([b, a]));
        check("navigation avoids a complete scan when one window is conclusive", () =>
        {
            using var source = new ScriptedSource(a, [a, b]);
            var read = SourceSelection.ReadFreshAsync(source, [11], _ => true, CancellationToken.None).GetAwaiter().GetResult();
            return !read.Complete && read.Folders.SequenceEqual([a]) && source.CompleteReads == 0 && source.Asked!.SequenceEqual([(nint)11]);
        });
        check("inconclusive or closed single reads fall back to a complete fresh scan", () =>
        {
            using var none = new ScriptedSource(null, [a, b]); using var closed = new ScriptedSource(a, [b]);
            var first = SourceSelection.ReadFreshAsync(none, [11], _ => true, CancellationToken.None).GetAwaiter().GetResult();
            var second = SourceSelection.ReadFreshAsync(closed, [11], f => f != a, CancellationToken.None).GetAwaiter().GetResult();
            return first.Complete && first.Folders.Count == 2 && second.Complete && second.Folders.SequenceEqual([b]);
        });
        check("a complete scan never shares a single-window result", () =>
        {
            using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
            using var source = new ExplorerSource(windows =>
            {
                if (windows is null) return [a, b];
                entered.Set(); release.Wait(); return [a];
            });
            var single = ((IExplorerSource)source).GetFreshFolderAsync([11], CancellationToken.None);
            if (!entered.Wait(2000)) return false;
            var complete = source.GetFoldersAsync(CancellationToken.None);
            release.Set();
            return single.GetAwaiter().GetResult() == a && complete.GetAwaiter().GetResult().Count == 2 && source.Statistics.MaximumConcurrentScans == 1;
        });
        check("a single-window read waits for its own fresh scan and survives a failed earlier one", () =>
        {
            using var entered = new ManualResetEventSlim(); using var release = new ManualResetEventSlim();
            using var source = new ExplorerSource(windows =>
            {
                if (windows is not null) return [changed];
                entered.Set(); release.Wait(); throw new ExplorerScanIncompleteException("Sentetik");
            });
            var earlier = source.GetFoldersAsync(CancellationToken.None);
            if (!entered.Wait(2000)) return false;
            var single = ((IExplorerSource)source).GetFreshFolderAsync([11], CancellationToken.None);
            release.Set();
            try { earlier.GetAwaiter().GetResult(); return false; } catch (ExplorerScanIncompleteException) { }
            return single.GetAwaiter().GetResult() == changed;
        });
        check("a stalled single-window read times out without queueing more Explorer work", () =>
        {
            using var release = new ManualResetEventSlim();
            using var source = new ExplorerSource(_ => { release.Wait(); return []; });
            bool TimesOut() { try { ((IExplorerSource)source).GetFreshFolderAsync([11], CancellationToken.None).GetAwaiter().GetResult(); return false; } catch (TimeoutException) { return true; } }
            try { return TimesOut() && TimesOut() && source.Statistics.ScanCount == 1; }
            finally { release.Set(); }
        });
        check("a pending automatic switch does not start a competing background scan", () => InSta(() => PreferencesTests.WithFile(path =>
        {
            using var source = new ScriptedSource(null, []);
            using var context = new FolderAppContext(Path.Combine(Path.GetDirectoryName(path)!, "shortcut.json"), source);
            using var dialog = new NativeWindowProbe("#32770");
            typeof(FolderAppContext).GetField("_foregroundWindow", Fields)!.SetValue(context, new Func<nint>(() => dialog.Handle));
            var pending = typeof(FolderAppContext).GetField("_pendingAuto", Fields)!;
            var reconcile = typeof(FolderAppContext).GetMethod("Reconcile", Fields)!;
            pending.SetValue(context, new AutoSwitchIntent(new(dialog.Handle, 1, 1, 1), new(11, 1, 1, 1), 1));
            reconcile.Invoke(context, null);
            if (source.CompleteReads != 0) return false;
            pending.SetValue(context, null);
            // The same holds while a navigation waits for released keys or a settled focus.
            var busy = typeof(FolderAppContext).GetField("_busy", Fields)!;
            busy.SetValue(context, true);
            reconcile.Invoke(context, null);
            if (source.CompleteReads != 0) return false;
            busy.SetValue(context, false);
            reconcile.Invoke(context, null);
            return source.CompleteReads == 1;
        })));
    }

    private sealed class ScriptedSource(FolderLocation? single, IReadOnlyList<FolderLocation> all) : IExplorerSource
    {
        internal int CompleteReads;
        internal IReadOnlyList<nint>? Asked;
        public Task<IReadOnlyList<FolderLocation>> GetFoldersAsync(CancellationToken token) { CompleteReads++; return Task.FromResult(all); }
        public Task<IReadOnlyList<FolderLocation>> GetFreshFoldersAsync(CancellationToken token) => GetFoldersAsync(token);
        public Task<FolderLocation?> GetFreshFolderAsync(IReadOnlyList<nint> windows, CancellationToken token) { Asked = windows; return Task.FromResult(single); }
        public void Dispose() { }
    }

    private static bool Queues(FolderAppContext context, uint ev, nint window, int objectId = 0)
    {
        var queued = typeof(FolderAppContext).GetField("_queued", Fields)!;
        queued.SetValue(context, false);
        typeof(FolderAppContext).GetMethod("OnWindowEvent", Fields)!.Invoke(context, [(nint)0, ev, window, objectId, 0, 7u, 0u]);
        return (bool)queued.GetValue(context)!;
    }

    private static bool WithDialogEvent(Func<FolderAppContext, nint, nint, bool> test, string className = "#32770") =>
        InSta(() => PreferencesTests.WithFile(path =>
        {
            using var context = new FolderAppContext(Path.Combine(Path.GetDirectoryName(path)!, "shortcut.json"), new EmptySource());
            using var dialog = new NativeWindowProbe(className);
            using var child = new NativeWindowProbe("Static", dialog.Handle);
            // The test never takes the person's real foreground window.
            typeof(FolderAppContext).GetField("_foregroundWindow", Fields)!.SetValue(context, new Func<nint>(() => dialog.Handle));
            return test(context, dialog.Handle, child.Handle);
        }));

    internal sealed class EmptySource : IExplorerSource
    {
        public Task<IReadOnlyList<FolderLocation>> GetFoldersAsync(CancellationToken token) => Task.FromResult<IReadOnlyList<FolderLocation>>([]);
        public Task<IReadOnlyList<FolderLocation>> GetFreshFoldersAsync(CancellationToken token) => GetFoldersAsync(token);
        public void Dispose() { }
    }

    /// <summary>A hidden window of a system class; it is never shown or activated.</summary>
    internal sealed class NativeWindowProbe : IDisposable
    {
        internal nint Handle { get; }
        internal NativeWindowProbe(string className, nint parent = 0, int id = 0, bool register = false)
        {
            if (register) RegisterClass(new WindowClass { Name = className, Procedure = DefaultProcedure });
            Handle = CreateWindowEx(0, className, "KlasorGecis probe", parent == 0 ? 0x80C80000 : 0x40000000, 20, 20, 180, 100, parent, id, 0, 0);
            if (Handle == 0) throw new InvalidOperationException("Native probe creation failed.");
        }
        public void Dispose() => DestroyWindow(Handle);
    }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateWindowExW")]
    private static extern nint CreateWindowEx(uint exStyle, string className, string title, uint style, int x, int y, int width, int height, nint parent, nint menu, nint instance, nint parameter);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint window);
    [DllImport("user32.dll")] private static extern bool ShowWindow(nint window, int command);
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WindowClass { public uint Style; public nint Procedure; public int ClassExtra, WindowExtra; public nint Instance, Icon, Cursor, Background; public string? Menu; public string Name; }
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "RegisterClassW")] private static extern ushort RegisterClass(in WindowClass definition);
    private static readonly nint DefaultProcedure = NativeLibrary.GetExport(NativeLibrary.Load("user32.dll"), "DefWindowProcW");

    internal static T InSta<T>(Func<T> action)
    {
        T result = default!; Exception? error = null;
        var thread = new Thread(() => { try { result = action(); } catch (Exception e) { error = e; } });
        thread.SetApartmentState(ApartmentState.STA); thread.Start(); thread.Join();
        if (error is not null) throw error;
        return result;
    }
}

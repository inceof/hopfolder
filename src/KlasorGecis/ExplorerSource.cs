using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace KlasorGecis;

/// <summary>
/// Reads Explorer's current filesystem views on one message-pumping STA.
/// Concurrent callers share one scan; a stalled Shell never creates more workers.
/// </summary>
internal interface IExplorerSource : IDisposable
{
    Task<IReadOnlyList<FolderLocation>> GetFoldersAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<FolderLocation>> GetFreshFoldersAsync(CancellationToken cancellationToken);
    /// <summary>
    /// Reads only as many of these windows, in order, as needed to verify one folder.
    /// Null means this shortcut was inconclusive and the caller needs a complete fresh read.
    /// </summary>
    Task<FolderLocation?> GetFreshFolderAsync(IReadOnlyList<nint> windows, CancellationToken cancellationToken) =>
        Task.FromResult<FolderLocation?>(null);
    /// <summary>Folders of the tabs behind the active one, as of the last complete read. For the menu only.</summary>
    IReadOnlyList<FolderLocation> BackgroundTabs => [];
}

internal sealed class ExplorerSource : IExplorerSource
{
    private static readonly TimeSpan SnapshotWait = TimeSpan.FromSeconds(3);
    private static readonly Guid TopLevelBrowser = new("4C96BE40-915C-11CF-99D3-00AA004AE837");
    private static readonly Guid ShellBrowserId = typeof(IExplorerShellBrowser).GUID;
    private static readonly Guid DispatchId = new("00020400-0000-0000-C000-000000000046");
    private static readonly IReadOnlyList<FolderLocation> Empty = Array.Empty<FolderLocation>();

    private readonly object gate = new();
    private readonly Thread worker;
    private readonly Func<IReadOnlyList<nint>?, IReadOnlyList<FolderLocation>> read;
    private Control? dispatcher;
    private TaskCompletionSource<IReadOnlyList<FolderLocation>>? request;
    // Set with a request that reads only these windows; its result is never a complete list.
    private IReadOnlyList<nint>? requestedWindows;
    private Task<IReadOnlyList<FolderLocation>>? observedRequest;
    private volatile IReadOnlyList<FolderLocation> backgroundTabs = Empty;
    // Worker thread only: the last complete scan's tabs by view window.
    private Dictionary<nint, FolderLocation> knownTabs = [];
    private volatile bool disposed;
    private bool unavailable;
    private long scanCount, scanTicks;
    private int activeScans, maxActiveScans;
    internal ExplorerStatistics Statistics => new(Interlocked.Read(ref scanCount),
        Interlocked.Read(ref scanTicks) * 1000d / Stopwatch.Frequency,
        Volatile.Read(ref maxActiveScans), worker.IsAlive ? 1 : 0);

    public IReadOnlyList<FolderLocation> BackgroundTabs => backgroundTabs;

    public ExplorerSource() : this(null) { }
    internal ExplorerSource(Func<IReadOnlyList<nint>?, IReadOnlyList<FolderLocation>>? read)
    {
        this.read = read ?? Read;
        worker = new Thread(WorkerMain) { IsBackground = true, Name = "Explorer source STA" };
        worker.SetApartmentState(ApartmentState.STA);
        worker.Start();
    }

    public Task<IReadOnlyList<FolderLocation>> GetFoldersAsync(CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<IReadOnlyList<FolderLocation>>(cancellationToken);

        Task<IReadOnlyList<FolderLocation>> snapshot;
        lock (gate)
        {
            if (disposed) return Task.FromCanceled<IReadOnlyList<FolderLocation>>(new CancellationToken(true));
            if (unavailable)
                return Task.FromException<IReadOnlyList<FolderLocation>>(new InvalidOperationException(Localizer.T("Explorer okuyucusu kullanılamıyor; programı yeniden başlatın.")));

            if (requestedWindows is not null) return GetFreshFoldersAsync(cancellationToken);
            snapshot = request is null ? StartRequest(null) : observedRequest!;
        }
        return cancellationToken.CanBeCanceled ? snapshot.WaitAsync(cancellationToken) : snapshot;
    }

    // The caller holds gate and the slot is free. Keep the slot occupied until the
    // actual COM call returns, even if every caller times out or cancels its own wait.
    private Task<IReadOnlyList<FolderLocation>> StartRequest(IReadOnlyList<nint>? windows)
    {
        request = new(TaskCreationOptions.RunContinuationsAsynchronously);
        requestedWindows = windows;
        var observed = observedRequest = WaitForSnapshotAsync(request.Task);
        if (dispatcher is not null) PostScan();
        return observed;
    }

    /// <summary>Returns a scan requested after this call, never a scan already in flight at entry.</summary>
    public async Task<IReadOnlyList<FolderLocation>> GetFreshFoldersAsync(CancellationToken cancellationToken)
    {
        Task<IReadOnlyList<FolderLocation>>? previous;
        lock (gate) previous = observedRequest;
        if (previous is not null) await WaitForReleaseAsync(previous, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        return await GetFoldersAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<FolderLocation?> GetFreshFolderAsync(IReadOnlyList<nint> windows, CancellationToken cancellationToken)
    {
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Task<IReadOnlyList<FolderLocation>> pending;
            bool own = false;
            lock (gate)
            {
                // The complete read that follows reports a stopped reader in the usual way.
                if (disposed || unavailable || windows.Count == 0) return null;
                if (request is null) { pending = StartRequest(windows); own = true; }
                else pending = observedRequest!;
            }
            if (own) return (await pending.WaitAsync(cancellationToken).ConfigureAwait(false)).FirstOrDefault();
            await WaitForReleaseAsync(pending, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task WaitForReleaseAsync(Task previous, CancellationToken cancellationToken)
    {
        try { await previous.WaitAsync(cancellationToken).ConfigureAwait(false); }
        // An earlier failed scan says nothing about the next one.
        catch (Exception error) when (error is not (TimeoutException or OperationCanceledException)) { }
        lock (gate)
        {
            // A timed-out COM call still owns the worker. Do not accept its old snapshot
            // or queue another worker behind it.
            if (!unavailable && ReferenceEquals(previous, observedRequest)) throw new TimeoutException(Localizer.T("Explorer yanıt vermiyor."));
        }
    }

    private static async Task<IReadOnlyList<FolderLocation>> WaitForSnapshotAsync(
        Task<IReadOnlyList<FolderLocation>> snapshot)
    {
        // A shared deadline never releases the worker slot. Preserve the timeout
        // as a failure so the UI can distinguish it from no open folders.
        return await snapshot.WaitAsync(SnapshotWait).ConfigureAwait(false);
    }

    private void WorkerMain()
    {
        try
        {
            using var control = new Control();
            _ = control.Handle;
            lock (gate)
            {
                if (disposed)
                    return;
                dispatcher = control;
                if (request is not null && !PostScan())
                    return;
            }
            // Shell COM needs an STA message loop, including between scans.
            Application.Run();
        }
        catch (Exception error)
        {
            Diagnostics.WriteError("source-worker", "message-loop", error);
        }
        finally
        {
            lock (gate)
            {
                dispatcher = null;
                unavailable = true;
                request?.TrySetException(new InvalidOperationException("Explorer okuyucusu durdu."));
                request = null; requestedWindows = null;
                observedRequest = null;
            }
        }
    }

    // The caller holds gate. There can be only one posted/running scan.
    private bool PostScan()
    {
        try
        {
            dispatcher!.BeginInvoke((Action)ReadRequestedSnapshot);
            return true;
        }
        catch (InvalidOperationException)
        {
            unavailable = true;
            request?.TrySetException(new InvalidOperationException(Localizer.T("Explorer okuyucusuna erişilemiyor.")));
            request = null; requestedWindows = null;
            return false;
        }
    }

    private void ReadRequestedSnapshot()
    {
        TaskCompletionSource<IReadOnlyList<FolderLocation>>? current;
        IReadOnlyList<nint>? windows;
        lock (gate) { current = request; windows = requestedWindows; }
        if (current is null)
            return;

        IReadOnlyList<FolderLocation> result = Empty;
        Exception? failure = null;
        long started = Stopwatch.GetTimestamp();
        int active = Interlocked.Increment(ref activeScans);
        maxActiveScans = Math.Max(maxActiveScans, active);
        Interlocked.Increment(ref scanCount);
        try
        {
            if (!disposed)
                result = read(windows);
        }
        catch (Exception error)
        {
            failure = error; // The caller records it with the step that needed the scan.
        }
        finally
        {
            Interlocked.Add(ref scanTicks, Stopwatch.GetTimestamp() - started);
            Interlocked.Decrement(ref activeScans);
            lock (gate)
            {
                if (ReferenceEquals(current, request))
                {
                    request = null; requestedWindows = null;
                    observedRequest = null;
                }
            }
            if (failure is not null) current.TrySetException(failure);
            else current.TrySetResult(disposed ? Empty : result);
        }
    }

    private IReadOnlyList<FolderLocation> Read(IReadOnlyList<nint>? windows) =>
        windows is null ? ReadFolders() : ReadFirstFolder(windows);

    /// <summary>
    /// The first window, in order, whose items agree on one folder. All of its tabs are
    /// inspected; later windows are read only when an earlier one shows no single folder.
    /// </summary>
    internal static T? SelectFirst<T>(IReadOnlyList<nint> windows, IReadOnlyList<nint> itemWindows,
        Func<int, T?> read, Func<T, bool> confirm) where T : class
    {
        foreach (nint window in windows)
        {
            T? found = null;
            bool ambiguous = false;
            for (int index = 0; index < itemWindows.Count; index++)
            {
                if (itemWindows[index] != window || read(index) is not { } candidate) continue;
                if (found is not null && !found.Equals(candidate)) ambiguous = true;
                found ??= candidate;
            }
            // A window that changed while being read is reread, never replaced by another one.
            if (found is not null && !ambiguous) return confirm(found) ? found : null;
        }
        return null;
    }

    private IReadOnlyList<FolderLocation> ReadFirstFolder(IReadOnlyList<nint> preferred)
    {
        var elapsed = Stopwatch.StartNew();
        object? shell = null, windows = null;
        var items = new List<object?>();
        try
        {
            int count = OpenWindows(ref shell, ref windows);
            var handles = new List<nint>(count);
            for (int index = 0; index < count; index++)
            {
                ThrowIfExpired(elapsed);
                object? item = ((dynamic)windows!).Item(index);
                items.Add(item);
                handles.Add(item is null ? 0 : ReadWindowHandle(item));
            }
            var found = SelectFirst(preferred, handles, index =>
            {
                ThrowIfExpired(elapsed);
                var candidate = items[index] is { } item ? ReadCandidate(item) : null;
                // A tab can be dragged to another window between these two reads.
                if (candidate is not null && candidate.Location.WindowHandle != handles[index])
                    throw new InvalidOperationException("Explorer item moved to another window.");
                return candidate;
            }, IsUnchanged);
            ThrowIfExpired(elapsed);
            return found is null ? Empty : [found.Location];
        }
        catch (Exception error) when (error is not TimeoutException)
        {
            // An item closed or navigated during enumeration. Its window is unknown, so
            // leave the decision to the complete read and its existing retry.
            Diagnostics.WriteError("source-read", "single-window", error);
            return Empty;
        }
        finally
        {
            foreach (object? item in items) ReleaseOwned(item);
            ReleaseOwned(windows);
            ReleaseOwned(shell);
        }
    }

    private void ThrowIfExpired(Stopwatch elapsed)
    {
        if (disposed || elapsed.Elapsed > SnapshotWait)
            throw new TimeoutException(Localizer.T("Explorer taraması zaman aşımına uğradı."));
    }

    private static int OpenWindows(ref object? shell, ref object? windows)
    {
        var shellType = Type.GetTypeFromProgID("Shell.Application");
        if (shellType is null || (shell = Activator.CreateInstance(shellType)) is null)
            throw new InvalidOperationException(Localizer.T("Windows Shell kullanılamıyor."));
        windows = ((dynamic)shell).Windows();
        if (windows is null)
            throw new InvalidOperationException(Localizer.T("Explorer pencereleri okunamadı."));

        int count = Convert.ToInt32(((dynamic)windows).Count, CultureInfo.InvariantCulture);
        // Do not truncate a tab collection and then assume it was unambiguous.
        if (count is < 0 or > 512)
            throw new InvalidOperationException(Localizer.T("Explorer pencere listesi güvenilir biçimde okunamadı."));
        return count;
    }

    private IReadOnlyList<FolderLocation> ReadFolders()
    {
        // A window that is closing or navigating can fail for a single enumeration.
        // Read once more before reporting that nothing could be read.
        for (int attempt = 0; ; attempt++)
        {
            var folders = ReadFoldersOnce(out var itemFailure);
            if (itemFailure is null) return folders;
            if (attempt == 1 || disposed)
                throw new ExplorerScanIncompleteException(Localizer.T("Explorer klasörlerine erişilemedi."), itemFailure);
            Thread.Sleep(80);
        }
    }

    /// <summary>Reports the last item failure only when no folder at all could be read.</summary>
    private IReadOnlyList<FolderLocation> ReadFoldersOnce(out Exception? incomplete)
    {
        incomplete = null;
        var elapsed = Stopwatch.StartNew();
        object? shell = null, windows = null;
        try
        {
            int count = OpenWindows(ref shell, ref windows);
            var candidates = new Dictionary<nint, Candidate>();
            var ambiguous = new HashSet<nint>();
            var tabs = new Dictionary<nint, FolderLocation>();
            Exception? failedItem = null;
            for (int index = 0; index < count; index++)
            {
                ThrowIfExpired(elapsed);
                object? item = null;
                try
                {
                    item = ((dynamic)windows!).Item(index);
                    if (item is null || ReadCandidate(item, tabs) is not { } candidate)
                        continue;
                    nint hwnd = candidate.Location.WindowHandle;
                    if (candidates.TryGetValue(hwnd, out var earlier) && earlier != candidate)
                        ambiguous.Add(hwnd);
                    else
                        candidates[hwnd] = candidate;
                }
                catch (Exception error)
                {
                    // Explorer can close/navigate an item during enumeration.
                    // One disconnected automation object must not hide other windows.
                    failedItem = error;
                }
                finally
                {
                    ReleaseOwned(item);
                }
            }

            ThrowIfExpired(elapsed);
            var result = new List<FolderLocation>(candidates.Count);
            foreach (var (hwnd, candidate) in candidates)
            {
                if (!ambiguous.Contains(hwnd) && IsUnchanged(candidate))
                    result.Add(candidate.Location);
            }
            if (result.Count == 0) incomplete = failedItem;
            knownTabs = tabs; backgroundTabs = tabs.Values.ToArray();
            return result.ToArray();
        }
        finally
        {
            ReleaseOwned(windows);
            ReleaseOwned(shell);
        }
    }

    private static bool IsUnchanged(Candidate candidate)
    {
        nint hwnd = candidate.Location.WindowHandle;
        return TryGetExplorerWindow(hwnd, out uint pid) && pid == candidate.Location.ProcessId
            && TryGetActiveMarker(hwnd, out var marker) && marker == candidate.Marker
            && MatchesView(hwnd, pid, candidate.ViewWindow, marker);
    }

    private static nint ReadWindowHandle(object item)
    {
        object rawHandle = ((dynamic)item).HWND;
        return rawHandle is nint pointer
            ? pointer : unchecked((nint)Convert.ToInt64(rawHandle, CultureInfo.InvariantCulture));
    }

    /// <summary>The active tab's folder. With a collection, a tab behind it is added there instead.</summary>
    private Candidate? ReadCandidate(object item, Dictionary<nint, FolderLocation>? tabs = null)
    {
        nint hwnd = ReadWindowHandle(item);
        if (!TryGetExplorerWindow(hwnd, out uint pid) || !TryGetActiveMarker(hwnd, out var marker))
            return null;

        object? browserObject = null;
        IExplorerShellView? view = null, confirmedView = null;
        try
        {
            // provider/browser are borrowed interface casts, not new owned RCWs.
            if (item is not IExplorerServiceProvider provider
                || provider.QueryService(TopLevelBrowser, ShellBrowserId, out browserObject) < 0
                || browserObject is not IExplorerShellBrowser browser
                || browser.QueryActiveShellView(out view) < 0 || view is null
                || view.GetWindow(out nint viewWindow) < 0)
                return null;
            if (!MatchesView(hwnd, pid, viewWindow, marker))
            {
                if (tabs is not null && IsBackgroundView(hwnd, viewWindow, marker)) ReadBackgroundTab(view, viewWindow, hwnd, pid, tabs);
                return null;
            }
            if (!TryReadViewPath(view, out string path))
                return null;

            // Read the folder from this verified view, never an arbitrary tab's
            // LocationURL. Recheck the view and path across navigation races.
            if (browser.QueryActiveShellView(out confirmedView) < 0 || confirmedView is null
                || !SameComIdentity(view, confirmedView)
                || confirmedView.GetWindow(out nint confirmedWindow) < 0 || confirmedWindow != viewWindow
                || !TryReadViewPath(confirmedView, out string confirmedPath)
                || !string.Equals(path, confirmedPath, StringComparison.Ordinal)
                || !TryGetExplorerWindow(hwnd, out uint currentPid) || currentPid != pid
                || !TryGetActiveMarker(hwnd, out var currentMarker) || currentMarker != marker
                || !MatchesView(hwnd, pid, viewWindow, currentMarker))
                return null;

            return new(new FolderLocation(hwnd, pid, path, DisplayName(path)), viewWindow, marker);
        }
        finally
        {
            // Each returned COM reference is released once on its owning STA.
            // No FinalReleaseComObject, and no extra release for interface aliases.
            ReleaseOwned(confirmedView);
            ReleaseOwned(view);
            ReleaseOwned(browserObject);
        }
    }

    private static string DisplayName(string path)
    {
        string trimmed = path.TrimEnd('\\');
        string name = System.IO.Path.GetFileName(trimmed);
        return string.IsNullOrEmpty(name) || trimmed.EndsWith(':') ? path : name;
    }

    private static bool IsBackgroundView(nint root, nint view, ActiveMarker marker) =>
        marker.Tab != 0 && view != 0 && view != marker.Tab && SourceNative.IsChild(root, view) && !SourceNative.IsChild(marker.Tab, view);

    // A menu suggestion only. Choosing it checks the folder itself again, so one read is
    // enough here and a failing tab never makes the scan of the active tabs incomplete.
    private void ReadBackgroundTab(IExplorerShellView view, nint viewWindow, nint hwnd, uint pid, Dictionary<nint, FolderLocation> tabs)
    {
        // Explorer builds a new view window for every folder. A tab that stayed behind with
        // the same one shows the same folder, so repeated scans skip the slow path read.
        if (knownTabs.TryGetValue(viewWindow, out var known) && known.WindowHandle == hwnd && known.ProcessId == pid) { tabs[viewWindow] = known; return; }
        try { if (TryReadViewPath(view, out string path)) tabs[viewWindow] = new(hwnd, pid, path, DisplayName(path)); }
        catch (Exception error) when (error is COMException or InvalidComObjectException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { }
    }

    private static bool TryReadViewPath(IExplorerShellView view, out string path)
    {
        path = "";
        object? document = null, folder = null, self = null;
        try
        {
            // SVGIO_BACKGROUND yields this Shell view's automation document.
            // https://learn.microsoft.com/windows/win32/api/shobjidl_core/nf-shobjidl_core-ishellview-getitemobject
            if (view.GetItemObject(0, DispatchId, out document) < 0 || document is null)
                return false;
            folder = ((dynamic)document).Folder;
            if (folder is null)
                return false;
            self = ((dynamic)folder).Self;
            return self is not null && CoreRules.TryNormalizePath((string?)((dynamic)self).Path, out path);
        }
        finally
        {
            ReleaseOwned(self);
            ReleaseOwned(folder);
            ReleaseOwned(document);
        }
    }

    private static bool TryGetExplorerWindow(nint hwnd, out uint pid)
    {
        pid = 0;
        if (hwnd == 0 || !SourceNative.IsWindow(hwnd) || !SourceNative.IsWindowVisible(hwnd)
            || SourceNative.GetAncestor(hwnd, 2) != hwnd
            || GetClassName(hwnd) is not ("CabinetWClass" or "ExploreWClass")
            || SourceNative.DwmGetWindowAttribute(hwnd, 14, out uint cloaked, sizeof(uint)) < 0
            || cloaked != 0 || SourceNative.GetWindowThreadProcessId(hwnd, out pid) == 0 || pid == 0)
            return false;

        using var process = SourceNative.OpenProcess(0x1000, false, pid);
        if (process.IsInvalid)
            return false;
        var name = new StringBuilder(32768);
        uint size = (uint)name.Capacity;
        return SourceNative.QueryFullProcessImageName(process, 0, name, ref size)
            && string.Equals(System.IO.Path.GetFileName(name.ToString()), "explorer.exe", StringComparison.OrdinalIgnoreCase);
    }

    private static bool TryGetActiveMarker(nint hwnd, out ActiveMarker marker)
    {
        // Windows 11 keeps inactive tab HWNDs visible. The selected ShellTabWindowClass
        // is first in sibling z-order; scope view discovery to that tab, then recheck
        // the marker before returning a snapshot. This Explorer detail is version-dependent.
        nint visibleTab = SourceNative.FindWindowEx(hwnd, 0, "ShellTabWindowClass", null);
        nint visibleView = 0;
        bool ambiguous = false;
        int descendants = 0;
        if (visibleTab != 0 && !SourceNative.IsWindowVisible(visibleTab))
        {
            marker = default;
            return false;
        }
        SourceNative.EnumChildWindows(visibleTab != 0 ? visibleTab : hwnd, (child, _) =>
        {
            if (++descendants > 4096)
            {
                ambiguous = true;
                return false;
            }
            if (!SourceNative.IsWindowVisible(child))
                return true;
            switch (GetClassName(child))
            {
                case "SHELLDLL_DefView":
                    if (visibleView != 0 && visibleView != child)
                        ambiguous = true;
                    visibleView = child;
                    break;
                case "ShellTabWindowClass":
                    if (visibleTab != 0 && visibleTab != child)
                        ambiguous = true;
                    visibleTab = child;
                    break;
            }
            return !ambiguous;
        }, 0);
        marker = new(visibleView, visibleTab);
        return !ambiguous && (visibleView != 0 || visibleTab != 0);
    }

    private static bool MatchesView(nint root, uint pid, nint view, ActiveMarker marker)
    {
        if (view == 0 || !SourceNative.IsWindow(view) || !SourceNative.IsWindowVisible(view)
            || !SourceNative.IsChild(root, view) || SourceNative.GetAncestor(view, 2) != root
            || SourceNative.GetWindowThreadProcessId(view, out uint viewPid) == 0 || viewPid != pid)
            return false;
        if (marker.Tab != 0 && view != marker.Tab && !SourceNative.IsChild(marker.Tab, view))
            return false;
        return marker.View == 0 || view == marker.View
            || SourceNative.IsChild(view, marker.View) || SourceNative.IsChild(marker.View, view);
    }

    private static string GetClassName(nint hwnd)
    {
        var name = new StringBuilder(256);
        return SourceNative.GetClassName(hwnd, name, name.Capacity) > 0 ? name.ToString() : "";
    }

    private static bool SameComIdentity(object left, object right)
    {
        nint first = 0, second = 0;
        try
        {
            first = Marshal.GetIUnknownForObject(left);
            second = Marshal.GetIUnknownForObject(right);
            return first == second;
        }
        finally
        {
            if (second != 0) Marshal.Release(second);
            if (first != 0) Marshal.Release(first);
        }
    }

    private static void ReleaseOwned(object? value)
    {
        if (value is null || !Marshal.IsComObject(value))
            return;
        try { Marshal.ReleaseComObject(value); }
        catch (InvalidComObjectException) { }
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed)
                return;
            disposed = true;
            request?.TrySetResult(Empty);
            try { dispatcher?.BeginInvoke((Action)Application.ExitThread); }
            catch (InvalidOperationException) { }
        }
        // Never Join/abort the worker or release its COM objects from another
        // apartment. A blocked background STA cannot hold up application exit.
    }

    private readonly record struct ActiveMarker(nint View, nint Tab);
    private sealed record Candidate(FolderLocation Location, nint ViewWindow, ActiveMarker Marker);

    private static class SourceNative
    {
        internal delegate bool EnumWindowProc(nint hwnd, nint lParam);
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool IsWindow(nint hwnd);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern nint FindWindowEx(nint parent, nint after, string className, string? title);
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool IsWindowVisible(nint hwnd);
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)] internal static extern bool IsChild(nint parent, nint child);
        [DllImport("user32.dll")] internal static extern nint GetAncestor(nint hwnd, uint flags);
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(nint hwnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern int GetClassName(nint hwnd, StringBuilder className, int capacity);
        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool EnumChildWindows(nint parent, EnumWindowProc callback, nint lParam);
        [DllImport("dwmapi.dll")]
        internal static extern int DwmGetWindowAttribute(nint hwnd, uint attribute, out uint value, uint size);
        [DllImport("kernel32.dll", SetLastError = true)]
        internal static extern SafeProcessHandle OpenProcess(uint access,
            [MarshalAs(UnmanagedType.Bool)] bool inherit, uint pid);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool QueryFullProcessImageName(SafeProcessHandle process,
            uint flags, StringBuilder name, ref uint size);
    }
}

/// <summary>Every readable item failed in one scan; usually a window closing or navigating.</summary>
internal sealed class ExplorerScanIncompleteException(string message, Exception? cause = null) : InvalidOperationException(message, cause);

internal readonly record struct ExplorerStatistics(long ScanCount, double ScanMilliseconds,
    int MaximumConcurrentScans, int WorkerCount);

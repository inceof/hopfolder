using System.Diagnostics;
using System.ComponentModel;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;

namespace HopFolder;

internal sealed class FolderAppContext : ApplicationContext, IAppSettings
{
    private readonly FolderBar _bar = new();
    private readonly IExplorerSource _source;
    private readonly FolderAvailability _availability = new();
    private readonly NotifyIcon _tray;
    private ToolStripMenuItem _enabledMenu = null!;
    private ToolStripMenuItem _problemMenu = null!;
    private ToolStripMenuItem _updateMenu = null!;
    private ToolStripSeparator _problemLine = null!;
    private readonly PreferencesStore _preferences;
    private readonly AutoSwitchPolicy _autoPolicy = new();
    private readonly Stopwatch _autoClock = Stopwatch.StartNew();
    private readonly RefreshPolicy _refreshPolicy = new();
    private AutoSwitchIntent? _pendingAuto;
    private AutoSwitchIntent? _activeAuto;
    private bool _foregroundHookAvailable, _foregroundWasExplorer;
    private int _incompleteScans;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 250 };
    private readonly HotkeyWindow _messages;
    private readonly ShortcutRegistration _shortcut;
    private readonly string _settingsPath;
    private readonly FolderPickerMenu _foldersMenu = new();
    private readonly Native.WinEventProc _callback;
    private readonly List<nint> _hooks = [];
    private readonly Dictionary<nint, (long Order, long ObservedAt)> _recency = [];
    private readonly Func<nint, bool> _windowExists = Native.IsWindow;
    private readonly Func<nint> _foregroundWindow = Native.GetForegroundWindow;
    private IReadOnlyList<FolderLocation> _folders = [];
    private IReadOnlyList<FolderLocation> _tabs = [];
    private FolderLocation? _selected;
    private DialogTarget? _target;
    private readonly PreviousFolder _previous = new();
    private long _targetDetectedAt;
    private CancellationTokenSource? _navigation;
    private readonly CancellationTokenSource _lifetime = new();
    private long _sequence;
    private nint _lastForeground;
    private bool _refreshing, _queued, _busy, _enabled = true, _disposed, _choosingSource;
    private string? _sourceError;
    private string? _settingsError;
    private nint _hotkeyAttempt;
    private ShortcutBinding? _shortcutReported;
    private FolderRequest? _failed;
    private string? _failedIn;
    private bool _failureShown;
    private long _menuDismissed;
    private SettingsWindow? _settingsWindow;
    private readonly UpdateCheck? _updates;
    // The first check waits until signing in to Windows is over and the network is up.
    private readonly System.Windows.Forms.Timer _updateTimer = new() { Interval = 60_000 };
    private bool _noticeIsUpdate;
    internal Action<string> OpenPage = ShowInBrowser;
    private readonly StartupSettingAction _startupAction = new(StartupSettings.IsEnabled, value =>
    {
        bool saved = StartupSettings.SetEnabled(value, out var error); return (saved, error);
    });

    internal FolderAppContext(string? settingsPath = null, IExplorerSource? source = null, bool firstRun = false, UpdateCheck? updates = null)
    {
        _updates = updates;
        _source = source ?? new ExplorerSource();
        _ = _bar.Handle;
        _messages = new HotkeyWindow(id => { if (_shortcut?.Active == true && id == _shortcut.Id) Navigate(); }, QueueUpdate, DispatchUpdate);
        _settingsPath = settingsPath ?? ShortcutSettings.FilePath;
        _preferences = new PreferencesStore(Path.Combine(Path.GetDirectoryName(_settingsPath)!, "folders.json"));
        Localizer.SetCurrent(_preferences.Current.Language);
        _bar.RefreshLanguage();
        _shortcut = new ShortcutRegistration(_messages.Handle, ShortcutSettings.Load(_settingsPath, out _settingsError));
        _bar.SetShortcut(_shortcut.Binding.DisplayText);
        _bar.NavigateRequested += request => Navigate(request);
        _bar.RetryRequested += () => Navigate(_failed);
        _bar.SizeChangeNeeded += () => { if (_target?.IsCurrent() == true) PositionBar(); };
        _bar.OtherFoldersRequested += ShowOtherFolders;
        _bar.BackRequested += () =>
        {
            if (_previous.For(_target, _target?.CurrentFolder()) is { } path && FolderRequest.Saved(FolderOrigin.Previous, path) is { } request) Navigate(request);
        };
        _foldersMenu.Closed += (_, e) =>
        {
            // The press that closes the menu is followed by a click on the same arrow.
            _menuDismissed = e.CloseReason == ToolStripDropDownCloseReason.AppClicked && _bar.PointerOverMenuButton ? Environment.TickCount64 : 0;
            _choosingSource = false; _bar.MarkMenu(false); QueueUpdate();
        };
        var menu = CreateTrayMenu();
        _tray = new NotifyIcon { Text = "HopFolder", Icon = MakeIcon(), Visible = true, ContextMenuStrip = menu };
        _tray.DoubleClick += (_, _) =>
        {
            _noticeIsUpdate = false;
            _tray.ShowBalloonTip(3500, "HopFolder", Localizer.T("Explorer'da bir klasör açın. Aç / Kaydet penceresindeki klasör satırının ilk düğmesine tıklayın veya ") + _shortcut.Binding.DisplayText + Localizer.T(" kullanın."), ToolTipIcon.Info);
        };
        _tray.BalloonTipClicked += (_, _) => { if (_noticeIsUpdate) OpenDownloadPage(); };
        _callback = OnWindowEvent;
        foreach (var range in new (uint Min, uint Max)[] { (3,3), (0x8001,0x8003), (0x800B,0x800B), (0x16,0x17) })
        {
            var hook = Native.SetWinEventHook(range.Min, range.Max, 0, _callback, 0, 0, 2);
            if (hook != 0) { _hooks.Add(hook); if (range.Min == 3) _foregroundHookAvailable = true; }
        }
        // Seed startup preference using Explorer's current z-order. Foreground events supersede these values.
        long z = 0;
        Native.EnumWindows((h, _) =>
        {
            if (Native.Class(h) is "CabinetWClass" or "ExploreWClass") _recency[h] = (--z, Environment.TickCount64);
            return true;
        }, 0);
        _timer.Tick += (_, _) => Reconcile();
        _timer.Start();
        if (_updates is not null)
        {
            _updateTimer.Tick += async (_, _) => { _updateTimer.Interval = 3_600_000; await CheckForUpdate(); };
            _updateTimer.Start();
        }
        NamedFolders.Refresh();
        Diagnostics.Write("started", "version=" + typeof(FolderAppContext).Assembly.GetName().Version + "; elevated=" + StartupSettings.IsAdministrator() + "; hooks=" + _hooks.Count);
        Localizer.Changed += ReplaceMenus;
        AppTheme.Changed += ReplaceMenus;
        if (firstRun)
        {
            _tray.BalloonTipTitle = "HopFolder"; _tray.BalloonTipText = FirstRun.Notice(_shortcut.Binding.DisplayText);
            _tray.BalloonTipIcon = ToolTipIcon.Info; _tray.ShowBalloonTip(8000);
        }
        QueueUpdate();
    }

    private ContextMenuStrip CreateTrayMenu()
    {
        _problemMenu = new ToolStripMenuItem { Name = "AppProblem", Available = false };
        _problemMenu.Click += (_, _) => ShowSettings();
        _problemLine = new ToolStripSeparator { Available = false };
        _updateMenu = new ToolStripMenuItem { Name = "NewVersion", Available = false };
        _updateMenu.Click += (_, _) => OpenDownloadPage();
        _enabledMenu = new ToolStripMenuItem(Localizer.T("Geçiş satırını göster")) { Name = "ShowRow", Checked = _enabled, CheckOnClick = false };
        _enabledMenu.Click += (_, _) => SetEnabled(!_enabled);
        var settings = new ToolStripMenuItem(Localizer.T("Ayarlar…")) { Name = "AppSettings" };
        settings.Click += (_, _) => ShowSettings();
        var exit = new ToolStripMenuItem(Localizer.T("Çıkış")) { Name = "Exit" };
        exit.Click += (_, _) => ExitThread();
        var menu = new ContextMenuStrip { ShowImageMargin = false, ShowCheckMargin = true };
        AppTheme.Style(menu);
        menu.Opening += (_, _) => ResetAutomatic();
        menu.Items.AddRange([_problemMenu, _problemLine, _updateMenu, _enabledMenu, settings, new ToolStripSeparator(), exit]);
        AppTheme.Space(menu);
        menu.RightToLeft = Localizer.IsRtl ? RightToLeft.Yes : RightToLeft.No;
        ShowProblem(); ShowNewVersion();
        return menu;
    }

    // Someone whose choice cannot be read may have turned the check off.
    private bool ChecksForUpdates => _preferences.Readable && _preferences.Current.UpdateCheckEnabled;
    private Version? NewVersion => ChecksForUpdates ? _updates?.Available : null;
    private void ShowNewVersion()
    {
        var version = NewVersion;
        _updateMenu.Text = version is null ? "" : Localizer.F("HopFolder {0} sürümünü indir", version.ToString(3));
        _updateMenu.Available = version is not null;
    }

    internal async Task CheckForUpdate()
    {
        if (_disposed || _updates is null || !ChecksForUpdates) return;
        await _updates.Check(_lifetime.Token);
        // The setting can be turned off, or the application closed, while the answer is on its way.
        if (_disposed) return;
        ShowNewVersion(); _settingsWindow?.RefreshState();
        if (NewVersion is not { } version || !_updates.Announce()) return;
        _noticeIsUpdate = true;
        _tray.BalloonTipTitle = Localizer.F("HopFolder {0} çıktı.", version.ToString(3)); _tray.BalloonTipText = Localizer.T("İndirme sayfasını açmak için tıklayın.");
        _tray.BalloonTipIcon = ToolTipIcon.Info; _tray.ShowBalloonTip(8000);
    }
    public void OpenDownloadPage() { if (NewVersion is { } version) OpenPage(UpdateCheck.PageOf(version)); }
    private static void ShowInBrowser(string address)
    {
        // Explorer hands the address to the browser of the person who is signed in, also when this application runs as administrator.
        try { using var process = Process.Start(new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), address) { UseShellExecute = false }); }
        catch (Exception e) { Diagnostics.WriteError("download-page", "explorer", e); }
    }

    /// <summary>The tray menu mentions the state of the program only when something is wrong.</summary>
    private void ShowProblem()
    {
        string? problem = Localizer.Message(_sourceError ?? _preferences.Error ?? _settingsError);
        _problemMenu.Text = problem ?? ""; _problemMenu.Available = _problemLine.Available = problem is not null;
    }

    private void ReplaceMenus()
    {
        if (_disposed) return;
        HideBar(); ResetAutomatic(); _foldersMenu.Close(); AppTheme.Style(_foldersMenu);
        var previous = _tray.ContextMenuStrip;
        _tray.ContextMenuStrip = CreateTrayMenu(); previous?.Dispose();
        _bar.RefreshLanguage(); QueueUpdate();
    }

    internal string? ApplyShortcut(ShortcutBinding candidate)
    {
        string? error = _shortcut.Apply(candidate, _settingsPath);
        if (error is null)
        {
            _settingsError = null; _hotkeyAttempt = 0; _shortcutReported = null;
            _bar.SetShortcut(_shortcut.Binding.DisplayText); QueueUpdate();
        }
        return error;
    }

    internal void ShowSettings()
    {
        if (_disposed) return;
        HideBar(); ResetAutomatic(); _foldersMenu.Close();
        if (_settingsWindow is null || _settingsWindow.IsDisposed)
        {
            _settingsWindow = new SettingsWindow(this);
            _settingsWindow.FormClosed += (_, _) => { _settingsWindow = null; ResetAutomatic(); QueueUpdate(); };
            _settingsWindow.Show();
        }
        else
        {
            if (_settingsWindow.WindowState == FormWindowState.Minimized) _settingsWindow.WindowState = FormWindowState.Normal;
            _settingsWindow.Activate();
        }
    }

    public AppSettingsState ReadSettings()
    {
        var state = _preferences.Current;
        return new(_enabled, state.AutoSwitchEnabled, state.HistoryEnabled, StartupSettings.IsEnabled(),
            _foregroundHookAvailable, _shortcut.Binding, state.Favorites, state.Recent.Length,
            _selected is not null && SourceSelection.IsLive(_selected) ? _selected : null,
            Localizer.Message(_preferences.Error ?? _settingsError), state.Language, ChecksForUpdates, NewVersion);
    }
    public string? SetLanguage(string code)
    {
        if (!_preferences.SetLanguage(code, out var error)) return error;
        Localizer.SetCurrent(code);
        return null;
    }
    public string? SetEnabled(bool value)
    {
        _enabled = value; _enabledMenu.Checked = value; ResetAutomatic();
        if (!value) _navigation?.Cancel(); Reconcile(); return null;
    }
    public string? SetAutomatic(bool value)
    {
        if (value && !_foregroundHookAvailable) return Localizer.T("Pencere geçişleri izlenemedi; elle geçiş kullanılabilir.");
        _preferences.SetAutoSwitch(value, out var error);
        if (!_preferences.Current.AutoSwitchEnabled && _activeAuto is not null) _navigation?.Cancel();
        ResetAutomatic(); QueueUpdate(); return error;
    }
    public string? SetHistory(bool value)
    {
        _preferences.SetHistory(value, out var error);
        QueueUpdate(); return error;
    }
    public string? SetStartup(bool value) => _startupAction.Apply(value);
    public string? SetUpdateCheck(bool value)
    {
        _preferences.SetUpdateCheck(value, out var error); ShowNewVersion();
        if (value && error is null) _ = CheckForUpdate();
        return error;
    }
    public string? SetShortcut(ShortcutBinding value) => ApplyShortcut(value);
    public string? ClearHistory() { _preferences.ClearHistory(out var error); QueueUpdate(); return error; }
    public string? AddCurrentFavorite()
    {
        if (_selected is null || !SourceSelection.IsLive(_selected)) return Localizer.T("Açık bir Explorer klasörü seçilemedi.");
        _preferences.AddFavorite(_selected.Path, _selected.DisplayName, out var error); QueueUpdate(); return error;
    }
    public string? AddFavoriteFolder(string path)
    {
        if (!CoreRules.TryNormalizePath(path, out var folder)) return Localizer.T("Bu konum bir klasör yolu değil.");
        if (_preferences.Current.Favorites.Any(f => string.Equals(f.Path, folder, StringComparison.OrdinalIgnoreCase)))
            return Localizer.T("Bu klasör zaten favorilerinizde.");
        _preferences.AddFavorite(folder, Path.GetFileName(folder.TrimEnd('\\')), out var error); QueueUpdate(); return error;
    }
    public string? RenameFavorite(string path, string displayName) { _preferences.RenameFavorite(path, displayName, out var error); QueueUpdate(); return error; }
    public string? MoveFavorite(string path, int offset) { _preferences.MoveFavorite(path, offset, out var error); QueueUpdate(); return error; }
    public string? RemoveFavorite(string path) { _preferences.RemoveFavorite(path, out var error); QueueUpdate(); return error; }
    public bool IsElevated => StartupSettings.IsAdministrator();
    public void OpenDiagnostics()
    {
        Diagnostics.Flush();
        try { Process.Start(new ProcessStartInfo("notepad.exe", Diagnostics.LogPath) { UseShellExecute = false }); }
        catch (Exception e) { Diagnostics.WriteError("log-open", "notepad", e); }
    }

    private void OnWindowEvent(nint hook, uint ev, nint hwnd, int objectId, int childId, uint thread, uint time)
    {
        if (_disposed || hwnd == 0) return;
        if (ev == 0x8001 && objectId == 0 && childId == 0)
        {
            // A queued destroy may refer to a previous owner of this HWND. Keep
            // a live observation made after it (also keep an ambiguous same tick).
            // No class/Shell lookup is possible or necessary for a dead window.
            long destroyedAt = WindowEventMilliseconds(time, Environment.TickCount64);
            if (_recency.TryGetValue(hwnd, out var visit) &&
                (visit.ObservedAt < destroyedAt || !_windowExists(hwnd))) _recency.Remove(hwnd);
            _autoPolicy.Destroyed(hwnd); _previous.Forget(hwnd);
            if (_pendingAuto?.Target.Handle == hwnd || _pendingAuto?.Source.Handle == hwnd) _pendingAuto = null;
            if (_activeAuto?.Target.Handle == hwnd || _activeAuto?.Source.Handle == hwnd) _navigation?.Cancel();
        }
        if (ev == 3)
        {
            var identity = WindowIdentity.Read(hwnd);
            var kind = Native.Class(hwnd) switch { "CabinetWClass" or "ExploreWClass" => ForegroundKind.Explorer,
                "#32770" => ForegroundKind.Dialog, _ => ForegroundKind.Other };
            if (kind == ForegroundKind.Explorer) _refreshPolicy.Invalidate();
            _pendingAuto = identity is { } id ? _autoPolicy.Observe(new(id, kind), _autoClock.ElapsedMilliseconds,
                _enabled && _foregroundHookAvailable && _preferences.Current.AutoSwitchEnabled) : null;
            if (identity is null) _autoPolicy.Reset();
            // Preserve the event's real window even when several foreground changes coalesce.
            if (Native.Class(hwnd) is "CabinetWClass" or "ExploreWClass")
            {
                _recency[hwnd] = (++_sequence, WindowEventMilliseconds(time, Environment.TickCount64));
            }
            if (_busy && hwnd != _target?.Handle) _navigation?.Cancel();
        }
        if (ev == 3 || (objectId == 0 && (hwnd == _target?.Handle || hwnd == _selected?.WindowHandle || ev == 0x8001)) ||
            (ev == 0x8002 && objectId == 0 && _target is null && CompletesForegroundDialog(hwnd)))
            QueueUpdate();
    }

    // A dialog comes to the foreground before its address bar and folder view exist.
    // Look again when one of its parts appears instead of waiting for the timer.
    private bool CompletesForegroundDialog(nint hwnd)
    {
        nint root = Native.GetAncestor(hwnd, 2);
        return root != 0 && root == _foregroundWindow() && Native.Class(root) == "#32770";
    }

    // Expand the event's wrapping DWORD tick into the current uptime epoch.
    private static long WindowEventMilliseconds(uint time, long now) =>
        now - unchecked((uint)now - time);

    private void QueueUpdate()
    {
        if (_queued || _disposed || _bar.IsDisposed) return;
        _queued = true;
        if (!_messages.PostUpdate()) _queued = false;
    }

    private void DispatchUpdate() { _queued = false; if (!_disposed) Reconcile(); }

    private void Reconcile()
    {
        if (_disposed) return;
        if (_choosingSource)
        {
            if (_target is null || !_target.IsCurrent()) _foldersMenu.Close();
            return;
        }
        var foreground = _foregroundWindow();
        // The source needs fast periodic polling while Explorer is being used.
        // Dialog navigation performs its own fresh read; avoid competing scans.
        bool active = Native.Class(foreground) is "CabinetWClass" or "ExploreWClass";
        bool changed = foreground != _lastForeground;
        if (changed)
        {
            _lastForeground = foreground;
            // Windows was possibly switched between light and dark while another window was in front.
            AppTheme.Refresh();
            _refreshPolicy.ForegroundChanged(_foregroundWasExplorer, active);
            _foregroundWasExplorer = active;
            if (active) _recency[foreground] = (++_sequence, Environment.TickCount64);
            if (_busy && foreground != _target?.Handle) _navigation?.Cancel();
        }
        if (!_enabled) { HideBar(); return; }
        // The settings window's own folder picker is not another program's file dialog.
        if (_settingsWindow is { IsHandleCreated: true } settings && Native.Owner(foreground) == settings.Handle) { _target = null; HideBar(); return; }
        // A running or pending switch reads its own source; a full scan would only delay it.
        if (!_busy && _pendingAuto?.Target.Handle != foreground && _refreshPolicy.ShouldRefresh(_autoClock.ElapsedMilliseconds, active, _refreshing)) RefreshSources(active);

        var previousSelection = _selected;
        var previousTarget = _target?.Handle;
        var ordered = SourceSelection.Order(_folders, _recency, SourceSelection.IsLive);
        _selected = ordered.FirstOrDefault();
        ShowProblem();
        if (_busy)
        {
            if (_target is null || (!_target.IsCurrent() && !_target.IsRearranging())) HideBar();
            else PositionBar();
            return;
        }
        if (_target is null || _target.Handle != foreground || !_target.IsCurrent())
        {
            _target = DialogTarget.Detect(foreground); _targetDetectedAt = _autoClock.ElapsedMilliseconds;
            if (_target is not null) NamedFolders.Refresh();
            UnregisterShortcut();
        }
        else CompleteTarget();
        if (previousTarget != _target?.Handle || previousSelection != _selected) _bar.SetStatus(null, false);
        if (_target is not null && _target.IsCurrent() && !_busy)
        {
            var pending = _pendingAuto; _pendingAuto = null;
            if (pending is not null && pending.Target.Matches(_target) && _enabled && _preferences.Current.AutoSwitchEnabled)
            {
                Navigate(autoIntent: pending);
                return;
            }
            if (_enabled && _foregroundHookAvailable && _preferences.Current.AutoSwitchEnabled && WindowIdentity.Read(_target.Handle) is { } id)
            {
                bool eligible = DialogInteraction.AllowsAutomatic(_target, ReadFilename(_target));
                _autoPolicy.Check(WindowIdentity.ForDialog(_target), eligible, _autoClock.ElapsedMilliseconds,
                    _enabled && _foregroundHookAvailable && _preferences.Current.AutoSwitchEnabled);
            }
        }
        var folderState = _preferences.Current;
        bool hasSaved = folderState.Favorites.Length > 0 || (folderState.HistoryEnabled && folderState.Recent.Length > 0);
        string? folder = _target?.CurrentFolder(), previous = _previous.For(_target, folder);
        // The dialog reached another folder after all, or the person moved it: the error is history.
        if (_failureShown && folder is not null && !string.Equals(folder, _failedIn, StringComparison.OrdinalIgnoreCase)) { _failureShown = false; _bar.SetStatus(null, false); }
        if (_target is null || (_selected is null && !hasSaved && previous is null)) { HideBar(); return; }
        if (_selected is null) UnregisterShortcut();
        if (_selected is not null && !_shortcut.Active && _hotkeyAttempt != _target.Handle)
        {
            _hotkeyAttempt = _target.Handle;
            if (!_shortcut.Register())
            {
                Diagnostics.Write("shortcut-unavailable", "The configured shortcut could not be registered.");
                // Said once; the tooltip of the front folder keeps the information.
                if (_shortcutReported != _shortcut.Binding) _bar.ShowNotice(Localizer.F("{0} kullanılamıyor", _shortcut.Binding.DisplayText), isError: true);
                _shortcutReported = _shortcut.Binding;
            }
        }
        _bar.SetContent(new(Row(ordered), _shortcut.Active, ordered.Count > 0 || hasSaved, previous));
        PositionBar();
    }

    private IReadOnlyList<FolderChoice> Row(IReadOnlyList<FolderLocation> open) => RowChoices.Build(open,
        SourceSelection.OtherTabs(SourceSelection.Order(_tabs, _recency, SourceSelection.IsLive), open), _preferences.Current.Favorites, _preferences.RecentFor(null));

    private async void RefreshSources(bool active)
    {
        if (_refreshing || _disposed) return;
        _refreshing = true; _refreshPolicy.Started(_autoClock.ElapsedMilliseconds);
        bool success = false, tolerated = false;
        try
        {
            var folders = await _source.GetFoldersAsync(_lifetime.Token);
            if (!_disposed) { _folders = folders; _sourceError = null; _incompleteScans = 0; success = true; }
        }
        catch (ExplorerScanIncompleteException e)
        {
            // Transient while a window closes or navigates. The earlier folders stay usable:
            // closed windows are filtered by liveness and every navigation rereads the source.
            if (!_disposed && ++_incompleteScans < 3) tolerated = true;
            else if (!_disposed)
            {
                _folders = [];
                _sourceError = Localizer.T("Explorer klasörleri okunamadı. HopFolder'ı yeniden başlatın.");
                if (_incompleteScans == 3) Diagnostics.WriteError("source-read", "repeated-incomplete-scans", e);
            }
        }
        catch (OperationCanceledException) { if (!_disposed) _folders = []; }
        catch (TimeoutException e)
        {
            Diagnostics.WriteError("source-read", "background-scan", e);
            if (!_disposed)
            {
                _folders = [];
                _sourceError = Localizer.T("Explorer yanıt vermiyor. Devam ederse HopFolder'ı yeniden başlatın.");
            }
        }
        catch (Exception e)
        {
            if (!_disposed)
            {
                _folders = [];
                _sourceError = Localizer.T("Explorer klasörleri okunamadı. HopFolder'ı yeniden başlatın.");
            }
            Diagnostics.WriteError("source-read", "background-scan", e);
        }
        finally
        {
            if (!tolerated) _tabs = success ? _source.BackgroundTabs : [];
            _refreshPolicy.Completed(active, success || tolerated);
            if (tolerated) _refreshPolicy.Invalidate();
            _refreshing = false; if (!_disposed) QueueUpdate();
        }
    }

    // A dialog can be recognized before its filename and type controls exist. Without
    // them their contents could not be protected, so keep looking while it is new.
    private void CompleteTarget()
    {
        if (_target is { } target && (target.FilenameEdit == 0 || target.FilterCombo == 0) &&
            _autoClock.ElapsedMilliseconds - _targetDetectedAt < 1500) _target = DialogTarget.Detect(target.Handle) ?? target;
    }

    private void PositionBar()
    {
        if (_target is null) return;
        CoreRules.AttachBar(Native.Frame(_target.Handle), Native.WorkArea(_target.Handle),
            () => (int)Native.GetDpiForWindow(_bar.Handle), _bar.Measure, bounds => _bar.AttachTo(_target.Handle, bounds));
    }

    internal static string? Outcome(NavigationResult result, bool automatic) =>
        result.Code == "already-there" ? automatic ? null : result.Message
            : result.Success && result.Interaction != InteractionRestore.Skipped ? null : result.Message;

    private string NameOf(FolderRequest? request) => request is null ? _selected?.DisplayName ?? ""
        : request.Origin == FolderOrigin.Favorite && _preferences.Current.Favorites.FirstOrDefault(f => string.Equals(f.Path, request.Path, StringComparison.OrdinalIgnoreCase)) is { } favorite
            ? favorite.DisplayName : request.ExplorerSource?.DisplayName ?? FolderChoice.NameOf(request.Path);

    private void HideBar()
    {
        if (_bar.Visible) _bar.Hide();
        UnregisterShortcut();
    }

    private void UnregisterShortcut()
    {
        _shortcut.Unregister(); _hotkeyAttempt = 0;
    }

    private void PopulateMenu(ContextMenuStrip menu, string? application, int maximumWidth, Action<FolderRequest> navigate)
    {
        var open = SourceSelection.Order(_folders, _recency, SourceSelection.IsLive);
        FolderMenu.Populate(menu, open, _preferences, application, _selected, navigate,
            error => { _failureShown = false; _bar.SetStatus(error, error is not null); QueueUpdate(); }, maximumWidth,
            () => _bar.BeginInvoke(() => ShowSettings()),
            SourceSelection.OtherTabs(SourceSelection.Order(_tabs, _recency, SourceSelection.IsLive), open), _bar.VisibleChoices, (int)Native.GetDpiForWindow(_bar.Handle));
    }

    private void ShowOtherFolders()
    {
        if (_busy || _target is null || !_target.IsCurrent()) return;
        if (Environment.TickCount64 - _menuDismissed < 500) { _menuDismissed = 0; return; }
        ResetAutomatic();
        var target = _target;
        var screen = Screen.FromControl(_bar).WorkingArea;
        int maximumWidth = screen.Width - 16;
        _foldersMenu.MaximumSize = new Size(maximumWidth, Math.Max(100, screen.Height - 16));
        PopulateMenu(_foldersMenu, _preferences.Current.HistoryEnabled ? ApplicationIdentity(target) : null, maximumWidth, request =>
        {
            _bar.BeginInvoke(() =>
            {
                if (!_disposed && _target == target && target.IsCurrent()) Navigate(request);
            });
        });
        if (_foldersMenu.Items.Count == 0) return;
        _choosingSource = true; _bar.MarkMenu(true);
        _foldersMenu.Show(_bar.Bounds, screen);
    }

    private static string? ReadFilename(DialogTarget target) => target.FilenameEdit != 0 && Native.TryReadText(target.FilenameEdit, out var name) ? name : null;
    private void ResetAutomatic() { _autoPolicy.Reset(); _pendingAuto = null; }

    private static string? ApplicationIdentity(DialogTarget target)
    {
        if (Native.ProcessCreation(target.ProcessId) != target.ProcessCreated) return null;
        string? path = Native.ProcessPath(target.ProcessId);
        return Native.ProcessCreation(target.ProcessId) == target.ProcessCreated ? path : null;
    }

    private async void Navigate(FolderRequest? requested = null, AutoSwitchIntent? autoIntent = null)
    {
        if (_busy || !_enabled || (requested is null && autoIntent is null && _selected is null) || _target is null || !_target.IsCurrent()) return;
        var target = _target = DialogTarget.Detect(_target.Handle) ?? _target;
        long historyEpoch = _preferences.HistoryEpoch;
        _activeAuto = autoIntent;
        ResetAutomatic();
        if (_choosingSource) _foldersMenu.Close();
        string step = "wait-for-input";
        _busy = true;
        _navigation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        _failed = requested;
        _failureShown = false; string? origin = target.CurrentFolder();
        void Fail(string message, string? folder = null, bool canRetry = true)
        {
            if (_disposed) return;
            _bar.SetStatus(message, true, canRetry: canRetry, folder: folder);
            // No folder at all means a place such as This PC; any folder after that is a change.
            _failedIn = target.CurrentFolder() ?? origin; _failureShown = true;
        }
        _bar.BeginProgress(Localizer.T("Klasöre geçiliyor…"), requested);
        try
        {
            if (autoIntent is not null)
            {
                var releaseClock = Stopwatch.StartNew();
                while (!Native.ModifiersReleased() || (Native.GetAsyncKeyState(1) & 0x8000) != 0)
                {
                    if (!target.IsCurrent() || releaseClock.ElapsedMilliseconds > 1200) return;
                    await Task.Delay(20, _navigation.Token);
                }
            }
            using var automaticInput = autoIntent is not null ? new InputMonitor() : null;
            if (automaticInput is not null && !automaticInput.Available) return;
            long initialInput = automaticInput?.Epoch ?? 0;
            if (autoIntent is not null)
            {
                var settleClock = Stopwatch.StartNew();
                while (!DialogInteraction.AllowsAutomatic(target, ReadFilename(target)))
                {
                    if (!target.IsCurrent() || settleClock.ElapsedMilliseconds > 350 || !automaticInput!.Unchanged(initialInput)) return;
                    await Task.Delay(20, _navigation.Token);
                }
            }
            // A window or tab may have changed since painting; do not reuse an earlier in-flight scan.
            string destination;
            if (requested is not null && requested.Origin != FolderOrigin.OpenExplorer)
            {
                if (!CoreRules.TryNormalizePath(requested.Path, out var savedPath))
                {
                    Fail(Localizer.T("Kayıtlı klasöre erişilemiyor; geçiş yapılmadı."));
                    return;
                }
                destination = savedPath;
            }
            else
            {
                step = "read-source";
                IReadOnlyList<nint> windows = autoIntent is not null ? [autoIntent.Source.Handle]
                    : requested?.ExplorerSource is { } wanted ? [wanted.WindowHandle] : SourceSelection.PreferredWindows(_recency);
                var (fresh, complete) = await SourceSelection.ReadFreshAsync(_source, windows, SourceSelection.IsLive, _navigation.Token);
                var ordered = SourceSelection.Order(fresh, _recency, SourceSelection.IsLive);
                var currentSource = autoIntent is not null
                    ? autoIntent.Source.IsLive ? ordered.FirstOrDefault(f => f.WindowHandle == autoIntent.Source.Handle && f.ProcessId == autoIntent.Source.ProcessId) : null
                    : requested?.ExplorerSource is { } chosen ? SourceSelection.Resolve(chosen, ordered) : ordered.FirstOrDefault();
                if (currentSource is null)
                {
                    Fail(Localizer.T("Kaynak klasör değişti veya kapandı; tekrar seçin."), canRetry: false);
                    return;
                }
                // One window is not the whole list; fill an empty list as soon as this ends.
                if (!complete && _folders.Count == 0) _refreshPolicy.Invalidate();
                _folders = complete ? fresh : SourceSelection.Merge(_folders, currentSource);
                // A menu choice does not become the preferred source: the next update would
                // switch back to the most recent one and clear this switch's result message.
                if (requested is null)
                {
                    _selected = currentSource;
                    // The row can still show the folder from before the visit to Explorer.
                    _bar.SetContent(new(Row(SourceSelection.Order(_folders, _recency, SourceSelection.IsLive)), _shortcut.Active, true, _previous.For(target, target.CurrentFolder())));
                    if (target.IsCurrent()) PositionBar();
                }
                destination = currentSource.Path;
            }
            step = "check-folder";
            var availability = await _availability.CheckAsync(destination, _navigation.Token);
            if (availability != FolderAvailabilityStatus.Directory)
            {
                Diagnostics.Write("folder-unavailable", "origin=" + (requested?.Origin.ToString() ?? "OpenExplorer") + "; status=" + availability);
                Fail(FolderAvailability.Describe(availability, NameOf(requested)), NameOf(requested));
                return;
            }
            if (autoIntent is not null && (!autoIntent.Target.Matches(target) || !autoIntent.Source.IsLive || !automaticInput!.Unchanged(initialInput) ||
                !_preferences.Current.AutoSwitchEnabled)) return;
            if (!target.IsCurrent())
            {
                Fail(Localizer.T("Kaynak veya dosya penceresi değişti; tekrar deneyin."));
                return;
            }
            if (autoIntent is not null && string.Equals(target.CurrentFolder(), destination, StringComparison.OrdinalIgnoreCase)) return;
            step = "navigate-dialog";
            string? before = target.CurrentFolder();
            var result = await DialogNavigator.NavigateAsync(target, destination, _navigation.Token,
                allowPointerMotion: autoIntent is null,
                releaseKey: requested is null && autoIntent is null ? _shortcut.Binding.Key : 0);
            Diagnostics.Write("navigation", result.Code + "; trigger=" + (autoIntent is not null ? "automatic" : requested?.Origin.ToString() ?? "manual") +
                "; filenamePreserved=" + result.FilenamePreserved + "; filterPreserved=" + result.FilterPreserved + "; focus=" + result.Interaction);
            if (result.ActualFolder is { } actual) _previous.Remember(target, before, actual);
            if (!_disposed)
            {
                string? message = Outcome(result, autoIntent is not null);
                if (result.Success && message is not null) _bar.ShowNotice(message);
                else if (message is not null) Fail(message);
                else _bar.SetStatus(null, false);
            }
            step = "record-history";
            if (result.Success && _preferences.Current.HistoryEnabled &&
                !_preferences.RecordSuccess(result.ActualFolder ?? destination, ApplicationIdentity(target), historyEpoch, out var historyError) && !_disposed)
                _bar.ShowNotice(historyError ?? Localizer.T("Klasöre geçildi; geçmiş kaydedilemedi."));
        }
        catch (OperationCanceledException)
        {
            if (!_disposed) _bar.SetStatus(null, false);
        }
        catch (TimeoutException e)
        {
            Diagnostics.WriteError("navigation-timeout", step, e);
            if (!_disposed)
            {
                _sourceError = Localizer.T("Explorer yanıt vermiyor. Devam ederse HopFolder'ı yeniden başlatın.");
                Fail(Localizer.T("Explorer yanıt vermiyor; geçiş yapılmadı."));
            }
        }
        catch (Exception e)
        {
            Diagnostics.WriteError("navigation-exception", step, e);
            Fail(Localizer.T("Geçiş tamamlanamadı; tekrar deneyin."));
        }
        finally
        {
            _navigation.Dispose(); _navigation = null; _busy = false; _activeAuto = null;
            if (!_disposed) { _bar.EndProgress(); QueueUpdate(); }
        }
    }

    protected override void ExitThreadCore()
    {
        Dispose(); base.ExitThreadCore();
    }

    protected override void Dispose(bool disposing)
    {
        if (!_disposed && disposing)
        {
            _disposed = true; _lifetime.Cancel(); _navigation?.Cancel();
            Localizer.Changed -= ReplaceMenus; AppTheme.Changed -= ReplaceMenus;
            _timer.Stop(); _timer.Dispose(); _updateTimer.Dispose();
            foreach (var hook in _hooks) Native.UnhookWinEvent(hook);
            _recency.Clear();
            _settingsWindow?.Dispose();
            _foldersMenu.Dispose();
            UnregisterShortcut(); _messages.Dispose(); _source.Dispose(); _availability.Dispose();
            _tray.Visible = false; _tray.ContextMenuStrip?.Dispose(); var icon = _tray.Icon; _tray.Dispose(); icon?.Dispose();
            _bar.Dispose(); _lifetime.Dispose();
            Diagnostics.Write("stopped", "");
        }
        base.Dispose(disposing);
    }

    public void RestartElevated()
    {
        if (StartupSettings.IsAdministrator()) return;
        try
        {
            // This always invokes Windows UAC; never auto-elevate at login.
            var info = new ProcessStartInfo(StartupSettings.ExecutablePath)
            {
                Verb = "runas", UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(StartupSettings.ExecutablePath)
            };
            info.ArgumentList.Add("--replace-instance");
            if (ProfilePaths.IsExplicit) { info.ArgumentList.Add("--profile-dir"); info.ArgumentList.Add(ProfilePaths.DirectoryPath); }
            using var child = Process.Start(info);
            if (child is null) throw new InvalidOperationException(Localizer.T("Yönetici süreci açılamadı."));
            Diagnostics.Write("elevation", "UAC approved; transitioning to elevated session");
            ExitThread();
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223)
        {
            Diagnostics.Write("elevation", "UAC cancelled");
        }
        catch (Exception e)
        {
            Diagnostics.WriteError("elevation-error", "restart-elevated", e);
            MessageBox.Show(Localizer.T("Yönetici moduna geçilemedi: ") + e.Message,
                "HopFolder", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private static Icon MakeIcon()
    {
        try
        {
            // Pull the same multi-size icon that is embedded in the EXE resources.
            using var icon = Icon.ExtractAssociatedIcon(StartupSettings.ExecutablePath);
            if (icon is not null) return (Icon)icon.Clone();
        }
        catch (Exception e) { Diagnostics.WriteError("tray-icon-fallback", "extract-icon", e); }
        using var bitmap = new Bitmap(32, 32);
        using var graphics = Graphics.FromImage(bitmap);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        using var dark = new SolidBrush(Color.FromArgb(23, 102, 112));
        using var fill = new SolidBrush(Color.FromArgb(51, 190, 169));
        graphics.FillRectangle(dark, 3, 6, 12, 7); graphics.FillRectangle(dark, 3, 10, 26, 17);
        graphics.FillPolygon(fill, [new Point(3,12), new Point(29,12), new Point(26,27), new Point(3,27)]);
        var handle = bitmap.GetHicon();
        try { using var wrapper = Icon.FromHandle(handle); return (Icon)wrapper.Clone(); }
        finally { DestroyIcon(handle); }
    }
    [DllImport("user32.dll")] private static extern bool DestroyIcon(nint icon);

    private sealed class HotkeyWindow : NativeWindow, IDisposable
    {
        private readonly Action<int> _navigate;
        private readonly Action _changed;
        private readonly Action _update;
        internal HotkeyWindow(Action<int> navigate, Action changed, Action update)
        {
            _navigate = navigate; _changed = changed; _update = update;
            CreateHandle(new CreateParams { Caption = "HopFolderMessageWindow", Parent = new nint(-3) });
        }
        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x312 && m.WParam is 1 or 2) _navigate((int)m.WParam);
            if (m.Msg is 0x7E or 0x2E0) _changed();
            if (m.Msg == 0x8001) _update();
            base.WndProc(ref m);
        }
        public void Dispose() => DestroyHandle();
        internal bool PostUpdate() => Native.PostMessage(Handle, 0x8001, 0, 0);
    }
}

using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace KlasorGecis;

/// <summary>A nonactivating, owned suggestion row. Navigation belongs to the caller.</summary>
internal sealed class FolderBar : Form
{
    private const int WsExNoActivate = 0x08000000;
    private const int WsExToolWindow = 0x00000080;
    private const int WsExAppWindow = 0x00040000;
    private const int GwlpHwndParent = -8;
    private const int WmMouseActivate = 0x0021;
    private const int MaNoActivate = 3;
    private const uint SwpNoActivate = 0x0010;
    private const uint SwpNoOwnerZOrder = 0x0200;
    private const uint SwpShowWindow = 0x0040;

    private readonly FolderButton[] _slots = new FolderButton[3];
    private readonly FolderButton _others, _back, _message;
    private readonly RowFonts _fonts = new();
    private readonly ToolTip _toolTip;
    private readonly System.Windows.Forms.Timer _notice = new() { Interval = 4000 };
    private readonly System.Windows.Forms.Timer _spin = new() { Interval = 80 };
    private RowContent _content = new([], false, false, null);
    private string[] _labels = [];
    private nint _dialog;
    private string? _status;
    private bool _isError, _informational, _canRetry;
    private FolderButton? _working;
    private long _previousShownAt;
    private string _shortcutText = "Ctrl+G";
    private int _revision;
    private Arrangement? _arrangement;
    private bool _outlined;
    private bool IsBusy => _status is not null && !_isError && !_informational;

    /// <summary>The folder chosen in the row; null for the front Explorer folder, which is read again.</summary>
    internal event Action<FolderRequest?>? NavigateRequested;
    internal event Action? OtherFoldersRequested, BackRequested, RetryRequested;
    /// <summary>The row needs another size because its message changed.</summary>
    internal event Action? SizeChangeNeeded;

    internal FolderBar()
    {
        Name = "KlasorGecisFolderBar";
        Text = "Klasör Geçiş";
        AccessibleName = "Klasör Geçiş";
        AccessibleRole = AccessibleRole.ToolBar;
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        ShowIcon = false;
        StartPosition = FormStartPosition.Manual;
        AutoScaleMode = AutoScaleMode.None;
        ClientSize = new Size(500, 40);
        DoubleBuffered = true;

        string[] names = ["NavigateFolderButton", "SecondFolderButton", "ThirdFolderButton"];
        for (int i = 0; i < 3; i++)
        {
            int index = i;
            _slots[i] = new FolderButton(_fonts, ButtonKind.Folder) { Name = names[i] };
            _slots[i].Click += (_, _) => Choose(index);
        }
        _others = new FolderButton(_fonts, ButtonKind.Menu) { Name = "OtherFoldersButton", Text = "▾" };
        _others.Click += (_, _) => OtherFoldersRequested?.Invoke();
        _message = new FolderButton(_fonts, ButtonKind.Message) { Name = "RowMessage" };
        _message.Click += (_, _) => { if (_canRetry) RetryRequested?.Invoke(); };
        _back = new FolderButton(_fonts, ButtonKind.Back) { Name = "PreviousFolderButton" };
        _back.Click += (_, _) =>
        {
            // The button can appear under the second click of a double click on the row.
            if (_content.Previous is not null && Environment.TickCount64 - _previousShownAt > SystemInformation.DoubleClickTime)
                BackRequested?.Invoke();
        };
        Controls.AddRange([.. _slots, _others, _message, _back]);

        _toolTip = new ToolTip
        {
            ShowAlways = true,
            InitialDelay = 550,
            ReshowDelay = 150,
            AutoPopDelay = 15000
        };
        _notice.Tick += (_, _) => SetStatus(null, false);
        _spin.Tick += (_, _) => { if (_working is { } button) { button.Turn += 30; button.Invalidate(); } };
        AppTheme.Changed += OnThemeChanged;
        UpdateContent();
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams parameters = base.CreateParams;
            parameters.ExStyle = (parameters.ExStyle | WsExNoActivate | WsExToolWindow) & ~WsExAppWindow;
            return parameters;
        }
    }

    /// <summary>Shows the folders, the menu arrow and the way back in one step.</summary>
    internal void SetContent(RowContent content)
    {
        if (HoldsPointer(content)) content = content with { Choices = _content.Choices };
        if (_content.SameAs(content)) return;
        if (_content.Previous is null && content.Previous is not null) _previousShownAt = Environment.TickCount64;
        _content = content;
        UpdateContent();
    }

    // A folder must not change under the pointer just before a click. The caller repeats its
    // content regularly, so the new folders appear as soon as the pointer has left the row.
    private bool HoldsPointer(RowContent next) => Visible && KeepsPlaces(_content.Choices, next.Choices) && Bounds.Contains(Cursor.Position);
    /// <summary>Only a change of the front Explorer folder may replace the folders at once.</summary>
    internal static bool KeepsPlaces(IReadOnlyList<FolderChoice> now, IReadOnlyList<FolderChoice> next) => now.Count > 0 && next.Count > 0 &&
        (now[0] == next[0] || (now[0].Request.Origin != FolderOrigin.OpenExplorer && next[0].Request.Origin != FolderOrigin.OpenExplorer));

    internal void SetShortcut(string text)
    {
        if (_shortcutText == text) return;
        _shortcutText = text;
        UpdateContent();
    }

    /// <summary>Folders that have a button now; the menu does not repeat them.</summary>
    internal IReadOnlyList<FolderChoice> VisibleChoices => _arrangement is not { } arrangement ? []
        : _content.Choices.Where((_, i) => arrangement.Parts.Any(part => part.Button == _slots[i])).ToArray();

    internal void MarkMenu(bool open) { _others.Open = open; _others.Invalidate(); }
    internal bool PointerOverMenuButton => Visible && _others.RectangleToScreen(_others.ClientRectangle).Contains(Cursor.Position);

    /// <summary>Marks the button that was used and disables the row until the switch ends.</summary>
    internal void BeginProgress(string message, FolderRequest? request)
    {
        int index = request is null ? 0 : _content.Choices.ToList().FindIndex(c => string.Equals(c.Path, request.Path, StringComparison.OrdinalIgnoreCase));
        var button = request?.Origin == FolderOrigin.Previous ? _back
            : index >= 0 ? _slots[index] : _others;
        SetStatus(message, false);
        // A folder without a button was chosen in the menu, so the menu arrow shows the progress.
        if (_arrangement?.Parts.Any(part => part.Button == button) != true) button = _others;
        _working = button; button.Working = true; button.Invalidate();
        if (SystemInformation.UIEffectsEnabled) _spin.Start();
    }

    /// <summary>
    /// A nonempty, nonerror message denotes work in progress and disables the row.
    /// An error stays until the folder or the dialog changes. Pass null to restore the normal row.
    /// Without room the folder name inside the message is shortened, not the words after it.
    /// </summary>
    internal void SetStatus(string? message, bool isError, bool informational = false, bool canRetry = false, string? folder = null)
    {
        _notice.Stop();
        if (_working is not null) { _spin.Stop(); _working.Working = false; _working.Turn = 0; _working = null; }
        message = string.IsNullOrWhiteSpace(message) ? null : message.Trim();
        if (_status == message && _isError == isError && _informational == informational && _canRetry == canRetry)
            return;

        _status = message; _message.Subject = folder ?? "";
        _isError = isError;
        _informational = informational;
        _canRetry = canRetry && isError && message is not null;
        UpdateContent();
        if (Visible) SizeChangeNeeded?.Invoke();
    }

    /// <summary>Shows brief information that clears itself unless another message replaces it.</summary>
    internal void ShowNotice(string message, bool isError = false)
    {
        SetStatus(message, isError, informational: !isError);
        _notice.Start();
    }

    internal void EndProgress() { if (IsBusy) SetStatus(null, false); }
    internal void RefreshLanguage() { _fonts.Reset(); UpdateContent(); }

    private void OnThemeChanged()
    {
        _outlined = IsHandleCreated && !AppTheme.Round(Handle);
        BackColor = AppTheme.Surface;
        Invalidate(true);
    }

    private void Choose(int index)
    {
        if (!Visible || !_slots[index].Enabled || index >= _content.Choices.Count) return;
        var request = _content.Choices[index].Request;
        NavigateRequested?.Invoke(index == 0 && request.Origin == FolderOrigin.OpenExplorer ? null : request);
    }

    /// <summary>
    /// The width without and with the way back. The room for its icon is always kept free,
    /// so nothing else moves when it appears.
    /// </summary>
    internal (int Anchor, int Width) Measure(int dpi, int limit)
    {
        var arrangement = Arrange(dpi, limit);
        return (arrangement.Anchor, arrangement.Width);
    }

    private Arrangement Arrange(int dpi, int limit)
    {
        if (_arrangement is { } known && known.Dpi == dpi && known.Limit == limit && known.Revision == _revision) return known;
        int Scale(int value) => Math.Max(1, (int)Math.Round(value * dpi / 96d));
        int TextWidth(string text, RowFont font) => TextRenderer.MeasureText(text, _fonts.Get(font, dpi), Size.Empty, FolderButton.Measuring).Width + Scale(1);
        int gap = Scale(2) * 2 + Scale(1), ends = Scale(4) * 2;
        int menu = _content.HasMenu ? Scale(30) + gap : 0, backIcon = Scale(40);
        int backText = Scale(12 + 16 + 7 + 11) + TextWidth(Localizer.T("Geri dön"), RowFont.Body);
        bool back = _content.Previous is not null, message = _status is not null && !IsBusy;
        var parts = new List<(FolderButton Button, int Width)>();

        int count = _content.Choices.Count;
        int Frame(int i) => IsFront(i) ? Scale(32 + 10 + 8) : Scale(11 + 15 + 8 + 11);
        int[] wanted = [.. _content.Choices.Select((_, i) => Math.Min(TextWidth(_labels[i], IsFront(i) ? RowFont.Strong : RowFont.Body), Scale(235)))];
        int[] texts = [];
        for (; count > 0; count--)
        {
            int budget = limit - ends - menu - backIcon - gap - Enumerable.Range(0, count).Sum(Frame) - gap * (count - 1);
            var some = wanted[..count];
            if (count > 1 && some.Select((width, i) => Math.Min(width, Scale(i == 0 ? 72 : 54))).Sum() > budget) continue;
            texts = Share(some, Math.Max(budget, Scale(20)));
            break;
        }
        int anchor = count == 0 ? ends + (back ? backText : 0) + menu
            : ends + Enumerable.Range(0, count).Sum(i => Frame(i) + texts[i]) + gap * (count - 1) + menu;

        if (message)
        {
            string retry = Localizer.T("Yeniden dene");
            int frame = Scale(12 + 12) + (_isError ? Scale(16 + 8) : 0) + (_canRetry ? Scale(10) + TextWidth(retry, RowFont.Message) : 0);
            int needed = TextWidth(_status!, RowFont.Message), least = Math.Min(needed, Scale(90)), symbol = count > 0 && IsFront(0) ? Scale(32) : Scale(11 + 15 + 11);
            bool front = count > 0;
            int Budget() => limit - ends - menu - frame - (back ? backIcon + gap : 0) - (front ? symbol + gap : 0);
            // In a narrow dialog the message is more useful than the other buttons.
            if (Budget() < least) back = false;
            if (Budget() < least) front = false;
            if (Budget() < least) menu = 0;
            int budget = Budget(), label = front ? Frame(0) - symbol : 0;
            int name = front ? Math.Min(wanted[0], Math.Max(limit < Scale(360) ? 0 : Scale(60), budget - label - needed)) : 0;
            if (budget - label - name < least) name = Math.Max(0, budget - label - least);
            if (front && name < Math.Min(wanted[0], Scale(30))) name = label = 0;
            if (front) parts.Add((_slots[0], symbol + label + name));
            if (menu > 0) parts.Add((_others, Scale(30)));
            parts.Add((_message, frame + Math.Max(Scale(20), Math.Min(needed, budget - label - name))));
            if (back) parts.Add((_back, backIcon));
        }
        else
        {
            for (int i = 0; i < count; i++) parts.Add((_slots[i], Frame(i) + texts[i]));
            if (menu > 0) parts.Add((_others, Scale(30)));
            if (back) parts.Add((_back, count == 0 || anchor + gap + backText <= limit ? backText : backIcon));
        }

        int width = ends + parts.Sum(part => part.Width) + gap * Math.Max(0, parts.Count - 1);
        var placed = new List<(FolderButton Button, int Left, int Width)>();
        int left = ends / 2;
        foreach (var (button, size) in parts) { placed.Add((button, Localizer.IsRtl ? width - left - size : left, size)); left += size + gap; }
        return _arrangement = new(dpi, limit, _revision, count == 0 ? width : anchor, width, placed);
    }

    // Long names give way first; short ones keep their full text.
    private static int[] Share(int[] wanted, int budget)
    {
        if (wanted.Sum() <= budget) return wanted;
        int left = budget, open = wanted.Length, cap = 0;
        foreach (int width in wanted.Order()) { cap = left / open; if (width > cap) break; left -= width; open--; }
        return [.. wanted.Select(width => Math.Min(width, cap))];
    }

    private bool IsFront(int index) => index == 0 && _content.Choices[0].Request.Origin == FolderOrigin.OpenExplorer;

    private void ApplyArrangement()
    {
        if (_arrangement is not { } arrangement) return;
        int Scale(int value) => Math.Max(1, (int)Math.Round(value * arrangement.Dpi / 96d));
        SuspendLayout();
        foreach (FolderButton button in Controls)
        {
            var part = arrangement.Parts.FirstOrDefault(p => p.Button == button);
            button.Dpi = arrangement.Dpi;
            if (part.Button is not null) button.Bounds = new Rectangle(part.Left, Scale(4), part.Width, Scale(32));
            button.Visible = part.Button is not null;
        }
        ResumeLayout(false);
        Invalidate();
    }

    /// <summary>Uses caller-supplied physical screen bounds; never activates either window.</summary>
    public void AttachTo(nint dialog, Rectangle bounds)
    {
        if (IsDisposed || Disposing)
            return;

        if (dialog == 0 || !IsWindow(dialog) || bounds.Width <= 0 || bounds.Height <= 0)
        {
            Hide();
            return;
        }

        _dialog = dialog;
        nint handle = Handle;
        ApplyArrangement();
        // A foreign owner can destroy this HWND without disposing the managed
        // Form or clearing Visible. Recreating only Handle leaves an empty row.
        foreach (FolderButton button in Controls) if (button.Visible) _ = button.Handle;
        if (!TrySetOwner(handle, dialog))
        {
            Hide();
            return;
        }

        if (!Visible)
        {
            Bounds = bounds;
            Show();
            // Form.Show may update native ownership; retain the actual file dialog as owner.
            if (!TrySetOwner(handle, dialog))
            {
                Hide();
                return;
            }
        }

        // HWND_TOP belongs to the ordinary z-order; this is deliberately not HWND_TOPMOST.
        if (!SetWindowPos(handle, 0, bounds.X, bounds.Y, bounds.Width, bounds.Height,
                SwpNoActivate | SwpNoOwnerZOrder | SwpShowWindow))
            Hide();
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        if (_dialog != 0 && IsWindow(_dialog))
            TrySetOwner(Handle, _dialog);
        OnThemeChanged();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        if (_arrangement is not { } arrangement) return;
        int line = Math.Max(1, (int)Math.Round(arrangement.Dpi / 96d)), height = (int)Math.Round(22 * arrangement.Dpi / 96d);
        using var brush = new SolidBrush(AppTheme.Border);
        foreach (var (one, other) in arrangement.Parts.Zip(arrangement.Parts.Skip(1)))
        {
            var (left, right) = one.Left < other.Left ? (one, other) : (other, one);
            e.Graphics.FillRectangle(brush, (left.Left + left.Width + right.Left - line) / 2, (Height - height) / 2, line, height);
        }
        if (!_outlined && !SystemInformation.HighContrast) return;
        using var pen = new Pen(AppTheme.Edge);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }

    protected override void OnDpiChanged(DpiChangedEventArgs e)
    {
        // Placement already accounts for the target monitor. Paint uses DeviceDpi.
        e.Cancel = true;
        base.OnDpiChanged(e);
        Invalidate(true);
    }

    protected override void OnSystemColorsChanged(EventArgs e)
    {
        base.OnSystemColorsChanged(e);
        OnThemeChanged();
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == WmMouseActivate)
        {
            m.Result = MaNoActivate;
            return;
        }

        base.WndProc(ref m);
    }

    private void UpdateContent()
    {
        _revision++;
        bool busy = IsBusy;
        _labels = FolderChoice.Labels(_content.Choices);
        for (int i = 0; i < _slots.Length; i++)
        {
            var button = _slots[i];
            bool used = i < _content.Choices.Count;
            button.Enabled = used && !busy;
            if (!used) { button.Text = ""; continue; }
            var choice = _content.Choices[i];
            button.Front = IsFront(i); button.Icon = choice.Icon; button.Text = _labels[i];
            button.Subject = _labels[i] == choice.Name ? "" : choice.Name;
            button.AccessibleName = Localizer.F("{0} klasörüne git: {1}", _labels[i], choice.Path);
            button.AccessibleDefaultActionDescription = Localizer.T("Klasöre git");
            string shortcut = !button.Front ? "" : _content.ShortcutAvailable
                ? Localizer.F("Kısayol: {0}.", _shortcutText) : Localizer.F("{0} kullanılamıyor; bu düğmeye tıklayın.", _shortcutText);
            button.AccessibleDescription = (Localizer.T("Açık dosya penceresinde bu klasöre geçin.") + " " + shortcut).TrimEnd();
            _toolTip.SetToolTip(button, shortcut.Length == 0 ? choice.Path : choice.Path + "\n" + shortcut);
        }
        _others.Enabled = _content.HasMenu && !busy;
        _others.AccessibleName = Localizer.T("Açık, favori ve son klasörler");
        _others.AccessibleDefaultActionDescription = Localizer.T("Klasörleri göster");
        _toolTip.SetToolTip(_others, Localizer.T("Açık klasörler, favoriler ve son klasörler"));
        _back.Text = Localizer.T("Geri dön");
        _back.Enabled = _content.Previous is not null && !busy;
        _back.AccessibleName = _back.AccessibleDefaultActionDescription = _content.Previous is null ? _back.Text : Localizer.F("Önceki klasöre dön: {0}", _content.Previous);
        _toolTip.SetToolTip(_back, _back.AccessibleName);
        _message.Text = busy ? "" : _status ?? "";
        _message.IsError = _isError; _message.Action = _canRetry ? Localizer.T("Yeniden dene") : null;
        _message.Enabled = _canRetry;
        _message.AccessibleName = _message.Action is null ? _message.Text : _message.Text + " " + _message.Action;
        _toolTip.SetToolTip(_message, _message.Text);
        // A disabled button gets no pointer messages; the row itself then shows the whole text.
        _toolTip.SetToolTip(this, _message.Enabled ? "" : _message.Text);
        // The next placement supplies the final size; until then the row keeps its last limits.
        if (_arrangement is { } last) { Arrange(last.Dpi, last.Limit); ApplyArrangement(); }
        else { Arrange((int)Native.GetDpiForWindow(Handle), (int)(500 * Native.GetDpiForWindow(Handle) / 96)); ApplyArrangement(); }
        foreach (Control button in Controls) button.Invalidate();
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            AppTheme.Changed -= OnThemeChanged;
            _toolTip.Dispose();
            _notice.Dispose(); _spin.Dispose();
        }

        base.Dispose(disposing);
        if (disposing) _fonts.Dispose();
    }

    private static bool TrySetOwner(nint window, nint owner)
    {
        Marshal.SetLastPInvokeError(0);
        nint previous = nint.Size == 8
            ? SetWindowLongPtr64(window, GwlpHwndParent, owner)
            : (nint)SetWindowLong32(window, GwlpHwndParent, unchecked((int)owner));
        return previous != 0 || Marshal.GetLastPInvokeError() == 0;
    }

    [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW", SetLastError = true)]
    private static extern nint SetWindowLongPtr64(nint window, int index, nint value);

    [DllImport("user32.dll", EntryPoint = "SetWindowLongW", SetLastError = true)]
    private static extern int SetWindowLong32(nint window, int index, int value);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(nint window, nint insertAfter, int x, int y,
        int width, int height, uint flags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindow(nint window);

    private sealed record Arrangement(int Dpi, int Limit, int Revision, int Anchor, int Width,
        IReadOnlyList<(FolderButton Button, int Left, int Width)> Parts);
    private enum ButtonKind { Folder, Menu, Message, Back }
    private enum RowFont { Body, Strong, Message, Small }

    /// <summary>Pixel fonts for one screen scale, shared by the buttons and the measurement.</summary>
    private sealed class RowFonts : IDisposable
    {
        private readonly Dictionary<RowFont, Font> fonts = [];
        private int dpi;
        internal Font Get(RowFont font, int scale)
        {
            if (dpi != scale) Reset();
            dpi = scale;
            if (fonts.TryGetValue(font, out var existing)) return existing;
            float size = font switch { RowFont.Message => 13f, RowFont.Small => 12f, _ => 14f } * scale / 96f;
            return fonts[font] = font == RowFont.Strong ? AppTheme.StrongFont(size, GraphicsUnit.Pixel) : new Font(Localizer.FontFamily, size, FontStyle.Regular, GraphicsUnit.Pixel);
        }
        internal void Reset() { foreach (var font in fonts.Values) font.Dispose(); fonts.Clear(); }
        public void Dispose() => Reset();
    }

    /// <summary>Shortens the name in front of the folder above, down to a few letters.</summary>
    internal static string FitTwin(string label, string name, Func<string, bool> fits)
    {
        if (!label.StartsWith(name, StringComparison.Ordinal)) return label;
        string above = label[name.Length..];
        while (name.Length > 4 && !fits(name + above)) name = AppTheme.Shorten(name);
        return name + above;
    }

    /// <summary>Retains Button accessibility and Invoke while bypassing mouse focus acquisition.</summary>
    private sealed class FolderButton : Button
    {
        internal const TextFormatFlags Measuring = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine;
        private const int WmLeftButtonDown = 0x0201;
        private const int WmLeftButtonUp = 0x0202;
        private const int WmLeftButtonDoubleClick = 0x0203;
        private readonly RowFonts _fonts;
        private readonly ButtonKind _kind;
        private bool _hovered;
        private bool _mouseDown;
        internal UiIcon Icon;
        internal bool Front, Working, IsError, Open;
        internal string? Action;
        internal string Subject = "";
        internal int Turn, Dpi = 96;

        internal FolderButton(RowFonts fonts, ButtonKind kind)
        {
            _fonts = fonts; _kind = kind;
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            UseVisualStyleBackColor = UseMnemonic = TabStop = CausesValidation = Visible = false;
            AccessibleRole = AccessibleRole.PushButton;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
                ControlStyles.UserMouse, true);
            // Keep Selectable: Button.PerformClick and its accessible Invoke require CanSelect.
            // Actual mouse-down processing is handled below without calling Select or Focus.
        }

        protected override void WndProc(ref Message m)
        {
            switch (m.Msg)
            {
                case WmMouseActivate:
                    m.Result = MaNoActivate;
                    return;
                case WmLeftButtonDown:
                case WmLeftButtonDoubleClick:
                    if (Enabled)
                    {
                        _mouseDown = true;
                        Capture = true;
                        Invalidate();
                    }
                    m.Result = 0;
                    return;
                case WmLeftButtonUp:
                    Point point = new(unchecked((short)m.LParam.ToInt64()),
                        unchecked((short)(m.LParam.ToInt64() >> 16)));
                    bool invoke = _mouseDown && Enabled && ClientRectangle.Contains(point);
                    ResetMouseDown();
                    m.Result = 0;
                    if (invoke)
                        PerformClick();
                    return;
            }

            base.WndProc(ref m);
        }

        protected override void OnMouseEnter(EventArgs e)
        {
            _hovered = true;
            Invalidate();
            base.OnMouseEnter(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            _hovered = false;
            Invalidate();
            base.OnMouseLeave(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool hovered = ClientRectangle.Contains(e.Location);
            if (_hovered != hovered)
            {
                _hovered = hovered;
                Invalidate();
            }
            base.OnMouseMove(e);
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            if (!Capture)
            {
                _mouseDown = false;
                Invalidate();
            }
            base.OnMouseCaptureChanged(e);
        }

        protected override void OnEnabledChanged(EventArgs e)
        {
            if (!Enabled)
                ResetMouseDown();
            base.OnEnabledChanged(e);
            Invalidate();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            if (!Visible)
            {
                _hovered = false;
                ResetMouseDown();
            }
            base.OnVisibleChanged(e);
        }

        private void ResetMouseDown()
        {
            _mouseDown = false;
            if (Capture)
                Capture = false;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            if (Width < 2 || Height < 2)
                return;

            var graphics = e.Graphics;
            bool contrast = SystemInformation.HighContrast, hot = Enabled && (_hovered || Open), full = Enabled || Working || _kind == ButtonKind.Message;
            Color back = hot ? _mouseDown && !contrast ? AppTheme.Border : AppTheme.Tint : AppTheme.Surface;
            Color Tone(Color color) => contrast && hot ? SystemColors.HighlightText : full ? color : AppTheme.Faded(color, AppTheme.Surface);
            Color text = Tone(AppTheme.Text), quiet = Tone(AppTheme.Muted);
            graphics.Clear(AppTheme.Surface);
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            if (hot) Fill(ClientRectangle, back);
            switch (_kind)
            {
                case ButtonKind.Folder when Front:
                    var badge = new Rectangle(0, 0, Height, Height);
                    var fill = contrast && hot ? SystemColors.HighlightText : full ? AppTheme.Primary : AppTheme.Faded(AppTheme.Primary, AppTheme.Surface);
                    Fill(Mirror(badge), fill);
                    Symbol(badge, 17, UiIcon.Go, contrast && hot ? SystemColors.Highlight : AppTheme.OnPrimary);
                    Caption(Height + Scale(10), Scale(8), Text, RowFont.Strong, text);
                    break;
                case ButtonKind.Folder:
                    Symbol(new Rectangle(Scale(11), 0, Scale(15), Height), 15, Icon, Working ? text : quiet);
                    Caption(Scale(11 + 15 + 8), Scale(11), Text, RowFont.Body, text);
                    break;
                case ButtonKind.Menu:
                    Symbol(ClientRectangle, 16, UiIcon.Chevron, text);
                    break;
                case ButtonKind.Back:
                    Symbol(new Rectangle(Scale(12), 0, Scale(16), Height), 16, UiIcon.Back, text);
                    if (Width > Scale(48)) Caption(Scale(12 + 16 + 7), Scale(11), Text, RowFont.Body, text);
                    break;
                case ButtonKind.Message:
                    Color tone = IsError ? Tone(AppTheme.Danger) : quiet;
                    if (IsError) Symbol(new Rectangle(Scale(12), 0, Scale(16), Height), 16, UiIcon.Warning, tone);
                    int action = Action is null ? 0 : TextRenderer.MeasureText(graphics, Action, _fonts.Get(RowFont.Message, Dpi), Size.Empty, Measuring).Width + Scale(2);
                    Caption(Scale(IsError ? 12 + 16 + 8 : 12), Scale(12) + (Action is null ? 0 : action + Scale(10)), Text, RowFont.Message, tone, wrap: true);
                    if (Action is not null)
                    {
                        Caption(Width - Scale(12) - action, Scale(12), Action, RowFont.Message, text);
                        var line = Mirror(new Rectangle(Width - Scale(12) - action, Height / 2 + Scale(8), action - Scale(2), Scale(1)));
                        using var brush = new SolidBrush(text); graphics.FillRectangle(brush, line);
                    }
                    break;
            }
            if (Focused && ShowFocusCues)
                ControlPaint.DrawFocusRectangle(graphics, Rectangle.Inflate(ClientRectangle, -Scale(2), -Scale(2)), text, back);

            Rectangle Mirror(Rectangle area) => Localizer.IsRtl ? area with { X = Width - area.Right } : area;
            void Fill(Rectangle area, Color color)
            {
                using var shape = AppTheme.Rounded(area, Scale(6)); using var brush = new SolidBrush(color);
                graphics.FillPath(brush, shape);
            }
            void Symbol(Rectangle area, int size, UiIcon icon, Color color)
            {
                area = Mirror(area); int side = Scale(size);
                var place = new Rectangle(area.X + (area.Width - side) / 2, area.Y + (area.Height - side) / 2, side, side);
                if (Working)
                {
                    using var pen = new Pen(color, Scale(2)) { StartCap = LineCap.Round, EndCap = LineCap.Round };
                    graphics.DrawArc(pen, Rectangle.Inflate(place, -Scale(1), -Scale(1)), Turn, 260);
                }
                else if (Localizer.IsRtl && icon is (UiIcon.Go or UiIcon.Back)) UiIcons.DrawMirrored(graphics, place, icon, color);
                else UiIcons.Draw(graphics, place, icon, color);
            }
            void Caption(int left, int right, string value, RowFont font, Color color, bool wrap = false)
            {
                if (Width - left - right < Scale(12)) return;
                var area = Mirror(new Rectangle(left, 0, Width - left - right, Height));
                var flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis;
                if (Localizer.IsRtl) flags |= TextFormatFlags.Right;
                if (_kind == ButtonKind.Folder ? Localizer.ReadsRtl(value) : Localizer.IsRtl) flags |= TextFormatFlags.RightToLeft;
                if (wrap && TextRenderer.MeasureText(graphics, value, _fonts.Get(font, Dpi), Size.Empty, Measuring).Width > area.Width)
                {
                    // A long message uses two smaller lines; the tooltip keeps the whole text.
                    var small = _fonts.Get(RowFont.Small, Dpi); flags = flags & ~TextFormatFlags.EndEllipsis | TextFormatFlags.WordBreak;
                    Size Taken(string part) => TextRenderer.MeasureText(graphics, part, small, new Size(area.Width, Height * 9), flags);
                    // A long name without spaces is not wrapped; it is then too wide instead of too high.
                    bool Fits(string part) => Taken(part) is var size && size.Height <= small.Height * 2 + 1 && size.Width <= area.Width;
                    // Windows cuts wrapped text without a sign. Shorten the folder name first, then the end.
                    string name = Subject;
                    if (name.Length > 0 && value.Contains(name, StringComparison.Ordinal))
                        while (name.Length > 6 && !Fits(value))
                        {
                            string shorter = AppTheme.Shorten(name);
                            value = value.Replace(name, shorter, StringComparison.Ordinal); name = shorter;
                        }
                    while (value.Length > 8 && !Fits(value)) value = AppTheme.Shorten(value);
                    int height = Math.Min(Height, Taken(value).Height);
                    TextRenderer.DrawText(graphics, value, small, new Rectangle(area.X, (Height - height) / 2, area.Width, height), color, flags);
                }
                else
                {
                    // Of two folders with the same name, the folder above must stay readable.
                    if (_kind == ButtonKind.Folder && Subject.Length > 0) value = FitTwin(value, Subject, part => TextRenderer.MeasureText(graphics, part, _fonts.Get(font, Dpi), Size.Empty, Measuring).Width <= area.Width);
                    TextRenderer.DrawText(graphics, value, _fonts.Get(font, Dpi), area, color, flags | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter);
                }
            }
        }

        private int Scale(int value) => Math.Max(1, (int)Math.Round(value * Dpi / 96d));
    }
}

/// <summary>What the row offers for the current file dialog.</summary>
internal sealed record RowContent(IReadOnlyList<FolderChoice> Choices, bool ShortcutAvailable, bool HasMenu, string? Previous)
{
    internal bool SameAs(RowContent other) => ShortcutAvailable == other.ShortcutAvailable && HasMenu == other.HasMenu &&
        Previous == other.Previous && Choices.SequenceEqual(other.Choices);
}

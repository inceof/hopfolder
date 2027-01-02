using System.Drawing.Drawing2D;

namespace HopFolder;

/// <summary>All settings on one page.</summary>
internal sealed class SettingsWindow : Form
{
    private readonly IAppSettings actions;
    private readonly Panel page = new() { Name = "SettingsContent", Dock = DockStyle.Fill, AutoScroll = true, Padding = new Padding(18, 14, 18, 18) };
    private readonly TableLayoutPanel content = new() { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1, Margin = Padding.Empty };
    private readonly Label error = new() { Name = "SettingsError", AutoSize = true, Dock = DockStyle.Top, Padding = new Padding(20, 12, 20, 2), AccessibleRole = AccessibleRole.Alert, Visible = false };
    private readonly Dictionary<string, ToggleSwitch> switches = [];
    private readonly ContextMenuStrip commands = new();
    private Label shortcutValue = null!, recentCount = null!, updateState = null!;
    private Button clearHistory = null!, download = null!, addFavorite = null!, chooseFavorite = null!;
    private TableLayoutPanel favorites = null!;
    private ComboBox language = null!;
    private string? favoriteFingerprint;
    private bool changingLanguage, built;
    private readonly int startDpi;
    private Icon? windowIcon;
    private readonly ToolTip tips = new() { ShowAlways = true, InitialDelay = 550, AutoPopDelay = 15000 };

    internal Func<IWin32Window, string?> PickFolder = ShowFolderPicker;

    internal SettingsWindow(IAppSettings actions)
    {
        this.actions = actions;
        Name = "HopFolderSettings"; Text = "HopFolder";
        Font = AppTheme.Body;
        // The scale is applied once, after everything exists; without this Windows Forms scales the empty window.
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(430, Math.Min(730, Math.Max(480, (Screen.PrimaryScreen?.WorkingArea.Height ?? 810) * 96 / DeviceDpi - 80)));
        MinimumSize = new Size(440, 420); MaximizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        try { Icon = windowIcon = Icon.ExtractAssociatedIcon(StartupSettings.ExecutablePath); } catch { }
        content.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        page.Controls.Add(content); Controls.Add(page); Controls.Add(error);
        Activated += (_, _) => RefreshState();
        Resize += (_, _) => error.MaximumSize = new Size(Math.Max(100, ClientSize.Width), 0);
        startDpi = DeviceDpi;
        Build();
        ResumeLayout(true);
        Localizer.Changed += Rebuild;
        AppTheme.Changed += Rebuild;
    }

    private void Build()
    {
        SuspendLayout(); content.SuspendLayout();
        // ToolTip retains registered controls even after Control.Dispose().
        tips.RemoveAll();
        foreach (Control control in content.Controls.Cast<Control>().ToArray()) control.Dispose();
        content.Controls.Clear(); content.RowStyles.Clear(); content.RowCount = 0;
        switches.Clear(); favoriteFingerprint = null;
        BackColor = page.BackColor = error.BackColor = AppTheme.Surface; ForeColor = AppTheme.Text; error.ForeColor = AppTheme.Danger;
        AppTheme.TitleBar(this);

        var general = Card();
        Add(general, SwitchRow("enabled", Localizer.T("Geçiş satırını göster"), "", actions.SetEnabled));
        Add(general, SwitchRow("automatic", Localizer.T("Dosya Gezgini’nden dönünce otomatik geç"), Localizer.T("Son baktığınız klasöre kendiliğinden geçer."), actions.SetAutomatic));
        var history = SwitchRow("history", Localizer.T("Son klasörleri hatırla"), " ", actions.SetHistory);
        clearHistory = Link(Localizer.T("Temizle"), "ClearHistory", () => { Apply(actions.ClearHistory()); switches["history"].Select(); });
        recentCount = LinkedDetail(history, "RecentCount", clearHistory);
        Add(general, history);
        Add(general, SwitchRow("startup", Localizer.T("Windows ile başlat"), "", actions.SetStartup));
        Add(content, general);

        Add(content, new Label { Text = Localizer.T("Favoriler"), AutoSize = true, Font = AppTheme.Strong, Margin = new Padding(14, 4, 14, 7) });
        var starred = Card();
        favorites = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 1, Margin = Padding.Empty };
        favorites.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Add(starred, favorites);
        chooseFavorite = Button("+  " + Localizer.T("Klasör seç…"), "ChooseFavorite", ChooseFavorite); chooseFavorite.AccessibleName = Localizer.T("Klasör seç…");
        addFavorite = Button(Localizer.T("Açık klasörü ekle"), "AddCurrentFavorite", () => { Apply(actions.AddCurrentFavorite()); if (!addFavorite.Enabled) chooseFavorite.Select(); });
        var buttons = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2, Padding = new Padding(17, 10, 17, 5), Margin = Padding.Empty };
        buttons.Controls.Add(chooseFavorite, 0, 0); buttons.Controls.Add(addFavorite, 1, 0); Add(starred, buttons);
        Add(content, starred);

        var other = Card();
        var change = Button(Localizer.T("Değiştir"), "ChangeShortcut", EditShortcut); change.AccessibleName = Localizer.T("Kısayolu değiştir");
        shortcutValue = new Label { Name = "CurrentShortcut", AutoSize = true, Anchor = AnchorStyles.None, Font = AppTheme.Body, ForeColor = AppTheme.Muted, Margin = new Padding(0, 0, 10, 0), AccessibleName = Localizer.T("Geçerli kısayol") };
        var shortcut = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Margin = Padding.Empty };
        change.Margin = Padding.Empty; shortcut.Controls.Add(shortcutValue, 0, 0); shortcut.Controls.Add(change, 1, 0);
        Add(other, Row(Localizer.T("Kısayol"), "", shortcut));
        Add(other, LanguageRow());
        var updates = SwitchRow("updates", Localizer.T("Yeni sürüm çıkınca haber ver"), " ", actions.SetUpdateCheck);
        download = Link(Localizer.T("İndir"), "DownloadUpdate", actions.OpenDownloadPage);
        updateState = LinkedDetail(updates, "UpdateState", download);
        Add(other, updates);
        var trouble = IconButton(UiIcon.Chevron, "Troubleshooting", Localizer.T("Sorun giderme"));
        trouble.Click += (_, _) => ShowCommands(trouble,
            Command("OpenDiagnostics", Localizer.T("Tanılama kaydını aç"), actions.OpenDiagnostics),
            Command("RestartElevated", Localizer.T(actions.IsElevated ? "Yönetici modu etkin" : "Yönetici olarak yeniden başlat"), actions.RestartElevated, !actions.IsElevated));
        Add(other, Row(Localizer.T("Sorun giderme"), Localizer.T("Satır bir programda çıkmıyorsa buraya bakın."), trouble));
        Add(content, other);
        if (built) Fit(content);
        built = true;
        content.ResumeLayout(true); ResumeLayout(true);
        Localizer.ApplyOrientation(this);
        RefreshState();
    }

    /// <summary>The form scales only what it held when it was made; later parts get the current screen scale here.</summary>
    private void Fit(Control control)
    {
        control.Scale(new SizeF(DeviceDpi / 96f, DeviceDpi / 96f));
        Localizer.ApplyOrientation(control);
        if (DeviceDpi != startDpi) Enlarge(control);
        void Enlarge(Control part)
        {
            foreach (Control child in part.Controls) Enlarge(child);
            part.Font = AppTheme.FontFor(part.Font.Size * DeviceDpi / startDpi, part.Font.Style);
        }
    }

    /// <summary>The language and the colors are part of every control, so the page is made again.</summary>
    private void Rebuild()
    {
        if (IsDisposed) return;
        void Now()
        {
            if (IsDisposed) return;
            var scroll = page.AutoScrollPosition; string? active = ActiveControl?.Name;
            Build(); page.AutoScrollPosition = new Point(-scroll.X, -scroll.Y);
            if (active is { Length: > 0 }) Controls.Find(active, true).FirstOrDefault()?.Select();
        }
        // Defer disposal of the language selector until its native change event ends.
        if (IsHandleCreated) BeginInvoke((Action)Now); else Now();
    }

    private TableLayoutPanel LanguageRow()
    {
        language = new LanguageBox { Name = "AppLanguage", Font = AppTheme.Body, DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.Flat,
            BackColor = AppTheme.Surface, ForeColor = AppTheme.Text, Width = 150, AccessibleName = Localizer.T("Uygulama dili") };
        language.Items.AddRange(Localizer.Languages);
        language.SelectedItem = Localizer.Languages.Single(l => l.Code == actions.ReadSettings().Language);
        language.SelectedIndexChanged += (_, _) =>
        {
            if (changingLanguage || language.SelectedItem is not LanguageOption choice || choice.Code == actions.ReadSettings().Language) return;
            changingLanguage = true;
            try { Apply(actions.SetLanguage(choice.Code)); }
            finally { changingLanguage = false; }
        };
        return Row(Localizer.T("Uygulama dili"), "", language);
    }

    private static void Add(TableLayoutPanel owner, Control control)
    {
        if (owner is SettingsCard && owner.RowCount > 0) Lined(control);
        owner.RowCount++; owner.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        control.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
        owner.Controls.Add(control, 0, owner.RowCount - 1);
    }
    private static Control Added(TableLayoutPanel owner, Control control) { Add(owner, control); return control; }
    private static SettingsCard Card()
    {
        var card = new SettingsCard { AutoSize = true, Dock = DockStyle.Top, ColumnCount = 1, Margin = new Padding(0, 0, 0, 14), BackColor = AppTheme.Canvas };
        card.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); return card;
    }
    private static Control Lined(Control row)
    {
        row.Paint += (_, e) => { using var pen = new Pen(AppTheme.Border); e.Graphics.DrawLine(pen, 0, 0, row.Width, 0); };
        return row;
    }
    private static Button Button(string text, string name, Action click)
    {
        var button = new ThemeButton { Text = text, Name = name, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, MinimumSize = new Size(76, 30), Margin = new Padding(0, 0, 8, 5), AccessibleName = text };
        button.Click += (_, _) => click(); return button;
    }
    private static Button Link(string text, string name, Action click)
    {
        var button = new ThemeButton(ThemeButton.Look.Link) { Name = name, Text = text, AccessibleName = text, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Margin = Padding.Empty, Font = AppTheme.Small };
        button.Click += (_, _) => click(); return button;
    }
    private Button IconButton(UiIcon icon, string name, string accessible)
    {
        var button = new ThemeButton(ThemeButton.Look.Icon, icon) { Name = name, Size = new Size(32, 32), AccessibleName = accessible };
        tips.SetToolTip(button, accessible); return button;
    }
    private static TableLayoutPanel Row(string title, string description, Control? action)
    {
        var row = new TableLayoutPanel { AutoSize = true, Dock = DockStyle.Top, ColumnCount = action is null ? 1 : 2, Padding = new Padding(14, 8, 12, 8), Margin = Padding.Empty, MinimumSize = new Size(0, 50) };
        row.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100)); row.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        if (action is not null) row.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        var labels = new TableLayoutPanel { AutoSize = true, Anchor = AnchorStyles.Left | AnchorStyles.Right, ColumnCount = 1, Margin = new Padding(0, 0, action is null ? 0 : 12, 0) };
        labels.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        labels.Controls.Add(new Label { Name = "RowTitle", Text = title, AutoSize = true, Dock = DockStyle.Top, Font = AppTheme.FontFor(9.75f), Margin = Padding.Empty });
        if (description.Length > 0) labels.Controls.Add(new Label { Name = "RowDescription", Text = description, AutoSize = true, Dock = DockStyle.Top, Font = AppTheme.Small, ForeColor = AppTheme.Muted, Margin = new Padding(0, 2, 0, 0) });
        row.Controls.Add(labels, 0, 0);
        if (action is not null) { action.Anchor = AnchorStyles.Right; action.Margin = Padding.Empty; row.Controls.Add(action, 1, 0); }
        return row;
    }
    private TableLayoutPanel SwitchRow(string key, string title, string detail, Func<bool, string?> change)
    {
        var toggle = new ToggleSwitch { Name = "Setting_" + key, AccessibleName = title, AccessibleDescription = detail.Trim(), BackColor = AppTheme.Canvas };
        toggle.Click += (_, _) => Apply(change(!toggle.Checked)); switches[key] = toggle;
        return Row(title, detail, toggle);
    }
    /// <summary>Puts a link behind the description of a row and returns the description.</summary>
    private static Label LinkedDetail(Control row, string name, Button link)
    {
        var text = row.Controls.Find("RowDescription", true).OfType<Label>().Single(); text.Name = name;
        var detail = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Margin = Padding.Empty };
        var texts = (TableLayoutPanel)text.Parent!; texts.Controls.Remove(text);
        text.Dock = DockStyle.None; text.Margin = Padding.Empty; text.Anchor = link.Anchor = AnchorStyles.Left; text.MaximumSize = new Size(245, 0);
        detail.Controls.Add(text, 0, 0); detail.Controls.Add(link, 1, 0); texts.Controls.Add(detail);
        return text;
    }
    private static ToolStripMenuItem Command(string name, string text, Action click, bool enabled = true)
    {
        var item = new ToolStripMenuItem(text) { Name = name, Enabled = enabled };
        item.Click += (_, _) => click(); return item;
    }
    private void ShowCommands(Control button, params ToolStripMenuItem[] items)
    {
        FillCommands(items);
        commands.Show(button, new Point(Localizer.IsRtl ? 0 : button.Width, button.Height + 2), Localizer.IsRtl ? ToolStripDropDownDirection.BelowRight : ToolStripDropDownDirection.BelowLeft);
    }
    private void FillCommands(ToolStripMenuItem[] items)
    {
        foreach (var old in commands.Items.Cast<ToolStripItem>().ToArray()) old.Dispose();
        commands.Items.Clear(); AppTheme.Style(commands); commands.ShowImageMargin = false;
        commands.RightToLeft = Localizer.IsRtl ? RightToLeft.Yes : RightToLeft.No;
        commands.Items.AddRange(items); AppTheme.Space(commands);
    }
    private void EditShortcut()
    {
        using var dialog = new ShortcutDialog(actions.ReadSettings().Shortcut, actions.SetShortcut);
        dialog.ShowDialog(this); RefreshState();
    }
    private void ChooseFavorite() { if (PickFolder(this) is { } folder) Apply(actions.AddFavoriteFolder(folder)); }
    private static string? ShowFolderPicker(IWin32Window owner)
    {
        using var dialog = new FolderBrowserDialog { Description = Localizer.T("Favorilere eklenecek klasörü seçin"), UseDescriptionForTitle = true, AddToRecent = false };
        return dialog.ShowDialog(owner) == DialogResult.OK ? dialog.SelectedPath : null;
    }
    private void RenameFavorite(FavoriteFolder favorite)
    {
        using var dialog = new RenameFavoriteDialog(favorite, name => actions.RenameFavorite(favorite.Path, name));
        dialog.ShowDialog(this); Apply(null); SelectFavorite(favorite.Path);
    }
    // The rows are rebuilt after a change; keep the keyboard on the same favorite.
    private void SelectFavorite(string path) =>
        (favorites.Controls.Find("FavoriteMenu", true).FirstOrDefault(b => Equals(b.Tag, path)) ?? chooseFavorite).Select();
    /// <summary>The commands of one favorite, in the order they are shown.</summary>
    private ToolStripMenuItem[] FavoriteCommands(FavoriteFolder favorite, int index, int count)
    {
        ToolStripMenuItem Move(string name, string text, int offset, bool enabled) => Command(name, text, () => { Apply(actions.MoveFavorite(favorite.Path, offset)); SelectFavorite(favorite.Path); }, enabled);
        return [Move("MoveFavoriteUp", Localizer.T("Yukarı taşı"), -1, index > 0),
            Move("MoveFavoriteDown", Localizer.T("Aşağı taşı"), 1, index < count - 1),
            Command("RenameFavorite", Localizer.T("Adını değiştir"), () => RenameFavorite(favorite)),
            Command("RemoveFavorite", Localizer.T("Favoriden kaldır"), () => { Apply(actions.RemoveFavorite(favorite.Path)); SelectFavorite(favorite.Path); })];
    }
    private void Apply(string? message)
    {
        error.Text = message ?? ""; error.Visible = message is not null;
        RefreshState();
        if (message is not null) AccessibilityNotifyClients(AccessibleEvents.SystemAlert, -1);
    }
    internal void RefreshState()
    {
        if (IsDisposed) return;
        var state = actions.ReadSettings();
        changingLanguage = true;
        language.SelectedItem = Localizer.Languages.Single(l => l.Code == state.Language);
        changingLanguage = false;
        foreach (var item in switches)
        {
            item.Value.Checked = item.Key switch { "enabled" => state.Enabled, "automatic" => state.Automatic, "history" => state.History, "updates" => state.UpdateCheck, _ => state.Startup };
            if (item.Key == "automatic") item.Value.Enabled = state.AutomaticAvailable;
        }
        shortcutValue.Text = state.Shortcut.DisplayText;
        recentCount.Text = state.RecentCount == 0 ? Localizer.T("Kaydedilmiş klasör yok.") : Localizer.F("{0} kayıt var. Kapatınca silinmez.", state.RecentCount);
        clearHistory.Visible = clearHistory.Enabled = state.RecentCount > 0;
        updateState.Text = state.NewVersion is { } version ? Localizer.F("HopFolder {0} çıktı.", version.ToString(3))
            : Localizer.F(state.UpdateCheck ? "Her gün GitHub’a bakar. Sürümünüz: {0}" : "Sürümünüz: {0}", UpdateCheck.Installed.ToString(3));
        download.Visible = download.Enabled = state.NewVersion is not null;
        if (state.Warning is not null && string.IsNullOrEmpty(error.Text)) { error.Text = state.Warning; error.Visible = true; }
        addFavorite.Enabled = state.CurrentFolder is not null && !state.Favorites.Any(f => string.Equals(f.Path, state.CurrentFolder.Path, StringComparison.OrdinalIgnoreCase));
        addFavorite.AccessibleDescription = state.CurrentFolder?.Path ?? Localizer.T("Açık bir Explorer klasörü bulunamadı.");
        string fingerprint = string.Join('\n', state.Favorites.Select(f => f.Path + "\t" + f.DisplayName));
        if (fingerprint == favoriteFingerprint) return;
        favoriteFingerprint = fingerprint;
        var scroll = page.AutoScrollPosition;
        content.SuspendLayout();
        foreach (var label in Data(favorites)) tips.SetToolTip(label, null);
        foreach (var button in favorites.Controls.Find("FavoriteMenu", true)) tips.SetToolTip(button, null);
        foreach (Control control in favorites.Controls.Cast<Control>().ToArray()) control.Dispose(); favorites.Controls.Clear();
        favorites.RowStyles.Clear(); favorites.RowCount = 0;
        foreach (var (index, favorite) in state.Favorites.Index())
        {
            var more = IconButton(UiIcon.More, "FavoriteMenu", Localizer.F("{0} için seçenekler", favorite.DisplayName)); more.Tag = favorite.Path;
            more.Click += (_, _) => ShowCommands(more, FavoriteCommands(favorite, index, state.Favorites.Length));
            var row = Row(favorite.DisplayName, favorite.Path, more);
            row.AccessibleName = favorite.DisplayName + ", " + favorite.Path;
            foreach (var label in row.Controls.OfType<TableLayoutPanel>().Single().Controls.OfType<Label>())
            {
                label.Name = "Data_" + label.Name;
                label.TextAlign = Localizer.IsRtl ? ContentAlignment.TopRight : ContentAlignment.TopLeft;
                label.AutoSize = false; label.AutoEllipsis = true; label.UseMnemonic = false; label.Height = (int)Math.Ceiling(label.Font.GetHeight(96f)) + 2;
                label.AccessibleName = label.Text; tips.SetToolTip(label, label.Text);
            }
            Fit(Added(favorites, index == 0 ? row : Lined(row)));
        }
        if (state.Favorites.Length == 0)
            Fit(Added(favorites, new Label { Font = AppTheme.Body, Text = Localizer.T("Henüz favoriniz yok. Bir klasör seçin veya Explorer'da açık olan klasörü ekleyin."), AutoSize = true, Dock = DockStyle.Top, ForeColor = AppTheme.Muted, Padding = new Padding(14, 12, 14, 10) }));
        content.ResumeLayout(true); page.AutoScrollPosition = new Point(-scroll.X, -scroll.Y);
    }
    private static IEnumerable<Control> Data(Control parent) => parent.Controls.Cast<Control>().SelectMany(c => Data(c).Prepend(c)).Where(c => c.Name.StartsWith("Data_", StringComparison.Ordinal)).ToArray();

    protected override void OnHandleCreated(EventArgs e) { base.OnHandleCreated(e); AppTheme.TitleBar(this); }

    protected override void Dispose(bool disposing)
    {
        if (disposing) { Localizer.Changed -= Rebuild; AppTheme.Changed -= Rebuild; tips.Dispose(); commands.Dispose(); windowIcon?.Dispose(); windowIcon = null; }
        base.Dispose(disposing);
    }

    /// <summary>The closed list looks like the buttons beside it; the open list stays native.</summary>
    private sealed class LanguageBox : ComboBox
    {
        internal LanguageBox() { DrawMode = DrawMode.OwnerDrawFixed; ItemHeight = 24; }
        protected override void ScaleControl(SizeF factor, BoundsSpecified specified)
        {
            base.ScaleControl(factor, specified);
            ItemHeight = Math.Max(1, (int)Math.Round(ItemHeight * factor.Height));
        }
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            bool chosen = (e.State & DrawItemState.Selected) != 0;
            using var brush = new SolidBrush(chosen ? AppTheme.Tint : AppTheme.Surface); e.Graphics.FillRectangle(brush, e.Bounds);
            Write(e.Graphics, GetItemText(Items[e.Index]), e.Bounds, chosen ? AppTheme.SelectedText : AppTheme.Text);
        }
        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg != 0x000F || Width < 2 || Height < 2) return;
            using var graphics = Graphics.FromHwnd(Handle);
            using var buffer = BufferedGraphicsManager.Current.Allocate(graphics, ClientRectangle);
            var canvas = buffer.Graphics; canvas.Clear(Parent?.BackColor ?? BackColor); canvas.SmoothingMode = SmoothingMode.AntiAlias;
            using (var shape = AppTheme.Rounded(new RectangleF(.5f, .5f, Width - 1.5f, Height - 1.5f), 6 * DeviceDpi / 96f))
            {
                using var brush = new SolidBrush(AppTheme.Surface); using var pen = new Pen(AppTheme.ControlBorder);
                canvas.FillPath(brush, shape); canvas.DrawPath(pen, shape);
            }
            int size = 14 * DeviceDpi / 96, inset = 9 * DeviceDpi / 96;
            UiIcons.Draw(canvas, new Rectangle(Localizer.IsRtl ? inset : Width - inset - size, (Height - size) / 2, size, size), UiIcon.Chevron, AppTheme.Text);
            var area = ClientRectangle; area.Width -= size + inset; if (Localizer.IsRtl) area.X += size + inset;
            Write(canvas, Text, area, AppTheme.Text);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(canvas, Rectangle.Inflate(ClientRectangle, -3, -3), AppTheme.Text, AppTheme.Surface);
            buffer.Render(graphics);
        }
        private void Write(Graphics graphics, string? text, Rectangle area, Color color)
        {
            var flags = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            if (Localizer.IsRtl) flags |= TextFormatFlags.Right | TextFormatFlags.RightToLeft;
            TextRenderer.DrawText(graphics, text, Font, Rectangle.Inflate(area, -10 * DeviceDpi / 96, 0), color, flags);
        }
    }

    private sealed class SettingsCard : TableLayoutPanel
    {
        internal SettingsCard() => DoubleBuffered = true;
        protected override void OnSizeChanged(EventArgs e)
        {
            base.OnSizeChanged(e);
            if (Width < 2 || Height < 2) return;
            using var shape = AppTheme.Rounded(new Rectangle(0, 0, Width, Height), 8 * DeviceDpi / 96f);
            var old = Region; Region = new Region(shape); old?.Dispose();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            // Without background colors the group needs an outline.
            if (!SystemInformation.HighContrast || Width < 2 || Height < 2) return;
            using var pen = new Pen(AppTheme.Border); e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
        }
    }

    private sealed class ToggleSwitch : CheckBox
    {
        internal ToggleSwitch()
        {
            AutoCheck = false; AutoSize = false; Size = new Size(48, 28); Cursor = Cursors.Hand;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor); e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            int inset = Math.Max(2, (int)Math.Round(4 * DeviceDpi / 96d));
            var track = new Rectangle(inset, inset, Math.Max(1, Width - inset * 2), Math.Max(1, Height - inset * 2));
            using var path = AppTheme.Rounded(track, track.Height / 2f);
            Color Tone(Color color) => Enabled ? color : AppTheme.Faded(color, BackColor);
            using var brush = new SolidBrush(Checked ? Tone(AppTheme.Primary) : BackColor);
            using var pen = new Pen(Tone(Checked ? AppTheme.Primary : AppTheme.ControlBorder));
            e.Graphics.FillPath(brush, path); e.Graphics.DrawPath(pen, path);
            int dot = Math.Max(1, track.Height * 12 / 20), side = (track.Height - dot) / 2;
            var dotBounds = new Rectangle(Checked != Localizer.IsRtl ? track.Right - dot - side : track.Left + side, track.Top + side, dot, dot);
            using var dotBrush = new SolidBrush(Tone(Checked ? AppTheme.OnPrimary : AppTheme.Muted));
            e.Graphics.FillEllipse(dotBrush, dotBounds);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(e.Graphics, ClientRectangle, AppTheme.Primary, BackColor);
        }
        protected override void OnCheckedChanged(EventArgs e) { base.OnCheckedChanged(e); Invalidate(); }
    }
}

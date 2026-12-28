namespace KlasorGecis;

/// <summary>Everything that has no button in the row: one list, folder names only.</summary>
internal static class FolderMenu
{
    internal static void Populate(ContextMenuStrip menu, IReadOnlyList<FolderLocation> folders,
        PreferencesStore preferences, string? application, FolderLocation? selected,
        Action<FolderRequest> navigate, Action<string?> changed, int maximumWidth, Action? settings = null,
        IReadOnlyList<FolderLocation>? tabs = null, IReadOnlyList<FolderChoice>? row = null, int? dpi = null)
    {
        // Item disposal, insertion and visibility changes all request layout.
        // Arrange once after the complete menu has its final visible items.
        menu.SuspendLayout();
        try { PopulateItems(menu, folders, preferences, application, selected, navigate, changed, maximumWidth, settings, tabs ?? [], row ?? [], dpi ?? menu.DeviceDpi); }
        finally { menu.ResumeLayout(true); }
    }

    private static void PopulateItems(ContextMenuStrip menu, IReadOnlyList<FolderLocation> folders,
        PreferencesStore preferences, string? application, FolderLocation? selected,
        Action<FolderRequest> navigate, Action<string?> changed, int maximumWidth, Action? settings,
        IReadOnlyList<FolderLocation> backgroundTabs, IReadOnlyList<FolderChoice> row, int dpi)
    {
        foreach (var item in menu.Items.Cast<ToolStripItem>().ToArray()) item.Dispose();
        menu.Items.Clear();
        menu.RightToLeft = Localizer.IsRtl ? RightToLeft.Yes : RightToLeft.No;
        menu.ShowItemToolTips = true;
        menu.ShowImageMargin = menu.ShowCheckMargin = false;
        int Scale(int value) => Math.Max(1, (int)Math.Round(value * dpi / 96d));
        int width = Math.Max(80, Math.Min(maximumWidth - Scale(12), Scale(298)));
        // DropDownMenu also measures its internal arrow/text columns. Bound the
        // native popup, not just the owner-drawn captions.
        menu.MaximumSize = new Size(width + Scale(12), menu.MaximumSize.Height);
        menu.MinimumSize = new Size(width + Scale(12), 0);

        var state = preferences.Current;
        bool listed(IEnumerable<FolderChoice> choices, string path) => choices.Any(c => string.Equals(c.Path, path, StringComparison.OrdinalIgnoreCase));
        FolderChoice[] Free(IEnumerable<FolderChoice?> choices, params FolderChoice[] shown) => choices.OfType<FolderChoice>()
            .Where(c => !listed(row, c.Path) && !listed(shown, c.Path)).DistinctBy(c => c.Path, StringComparer.OrdinalIgnoreCase).ToArray();
        // Two windows can show the same folder; one line is enough, because both lead there.
        var open = Free(folders.Select(FolderChoice.Open));
        var tabs = Free(backgroundTabs.Select(t => FolderChoice.Saved(FolderOrigin.ExplorerTab, t.Path, t.DisplayName)), open);
        var favorites = Free(state.Favorites.Select(f => FolderChoice.Saved(FolderOrigin.Favorite, f.Path, f.DisplayName)));
        var recent = Free(preferences.RecentFor(application).Select(r => FolderChoice.Saved(FolderOrigin.Recent, r.Path)), [.. open, .. tabs, .. favorites]);
        FolderChoice[] all = [.. row, .. open, .. tabs, .. favorites, .. recent];
        var labels = all.Zip(FolderChoice.Labels(all)).DistinctBy(pair => pair.First).ToDictionary(pair => pair.First, pair => pair.Second);

        MenuRow Line(FolderChoice choice)
        {
            var item = new MenuRow(labels[choice], choice.Icon, width, dpi) { Tag = choice.Request, ToolTipText = choice.Path, AccessibleName = labels[choice] + ", " + choice.Path };
            item.Click += (_, _) => navigate(choice.Request);
            return item;
        }
        void Separate() { if (menu.Items.Count > 0 && menu.Items[^1] is not ToolStripSeparator) menu.Items.Add(new ToolStripSeparator { Margin = new Padding(Scale(10), Scale(4), Scale(10), Scale(4)) }); }

        foreach (var choice in open) menu.Items.Add(Line(choice));
        // A long tab list must not push the folders and commands off the screen.
        int first = tabs.Length > 7 ? 6 : tabs.Length;
        foreach (var choice in tabs.Take(first)) menu.Items.Add(Line(choice));
        if (tabs.Length > first) Fold("MoreBackgroundTabs", Localizer.F("{0} sekme daha", tabs.Length - first), UiIcon.Tab, tabs[first..], count: false);
        Separate();
        foreach (var choice in favorites) menu.Items.Add(Line(choice));
        Separate();
        if (recent.Length > 0) { Fold("RecentFolders", Localizer.T("Son klasörler"), UiIcon.Clock, recent, count: true); Separate(); }

        if (selected is not null)
        {
            bool exists = state.Favorites.Any(f => string.Equals(f.Path, selected.Path, StringComparison.OrdinalIgnoreCase));
            string full = FolderChoice.Open(selected).Name, pattern = Localizer.T(exists ? "{0} klasörünü favoriden kaldır" : "{0} klasörünü favoriye ekle");
            int room = settings is null ? width : width - Scale(38);
            // A long name is shortened, so the command itself always stays readable.
            string name = full;
            while (name.Length > 3 && TextRenderer.MeasureText(string.Format(pattern, name), AppTheme.FontFor(9.75f, dpi), Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix).Width > room - Scale(38 + 4))
                name = AppTheme.Shorten(name);
            var toggle = new MenuRow(string.Format(pattern, name), exists ? UiIcon.StarFilled : UiIcon.Star, room, dpi, command: true) { Name = "ToggleFavorite", AccessibleName = string.Format(pattern, full), ToolTipText = selected.Path };
            toggle.Click += (_, _) =>
            {
                string? error;
                if (exists) preferences.RemoveFavorite(selected.Path, out error);
                else preferences.AddFavorite(selected.Path, selected.DisplayName, out error);
                changed(error);
            };
            menu.Items.Add(toggle);
        }
        if (settings is not null)
        {
            string text = Localizer.T("Ayarlar");
            // Beside the favorite command: the negative margin places the gear on the same line.
            var gear = selected is null ? new MenuRow(text, UiIcon.Settings, width, dpi)
                : new MenuRow(text, UiIcon.Settings, Scale(36), dpi, iconOnly: true) { Margin = new Padding(Scale(6) + width - Scale(36), -Scale(36), 0, 0) };
            gear.Name = "FolderSettings"; gear.AccessibleName = gear.ToolTipText = text;
            gear.Click += (_, _) => settings();
            menu.Items.Add(gear);
        }

        if (menu.Items.Count > 0)
        {
            menu.Items[0].Margin = menu.Items[0].Margin with { Top = Scale(4) };
            menu.Items[^1].Margin = menu.Items[^1].Margin with { Bottom = Scale(4) };
        }

        // Opens in place instead of in a second window beside the menu.
        void Fold(string name, string title, UiIcon icon, FolderChoice[] choices, bool count)
        {
            var heading = new MenuRow(title, icon, width, dpi, detail: count ? choices.Length.ToString(System.Globalization.CultureInfo.CurrentCulture) : "", folds: true)
            { Name = name, AccessibleName = count ? title + ", " + choices.Length : title };
            menu.Items.Add(heading);
            var lines = choices.Select(Line).ToArray();
            // Folded lines stay out of the menu: hidden ones would break the scrolling of a long menu.
            heading.Disposed += (_, _) => { foreach (var line in lines) line.Dispose(); };
            heading.Click += (_, _) =>
            {
                heading.Expanded = !heading.Expanded;
                menu.SuspendLayout();
                int next = menu.Items.IndexOf(heading) + 1;
                foreach (var (index, line) in lines.Index()) if (heading.Expanded) menu.Items.Insert(next + index, line); else menu.Items.Remove(line);
                menu.ResumeLayout(true);
                (menu as FolderPickerMenu)?.Place();
            };
        }
    }

    /// <summary>One 36-pixel line: icon, name and, for a folded group, its count and arrow.</summary>
    internal sealed class MenuRow : ToolStripMenuItem
    {
        private readonly string title, detail;
        private readonly UiIcon icon;
        private readonly bool iconOnly, command;
        private readonly int width, height, dpi;
        internal readonly bool Folds;
        internal bool Expanded;

        internal MenuRow(string title, UiIcon icon, int width, int dpi, string detail = "", bool iconOnly = false, bool folds = false, bool command = false)
        {
            (this.title, this.icon, this.width, this.dpi, this.detail, this.iconOnly, this.command, Folds) = (title, icon, width, dpi, detail, iconOnly, command, folds);
            height = (int)Math.Round(36 * dpi / 96d);
            Text = title.Replace("&", "&&"); Padding = Padding.Empty;
            AutoSize = false; Size = new Size(width, height);
            Margin = new Padding(height / 6, 0, height / 6, 0);
        }

        public override Size GetPreferredSize(Size constrainingSize) => new(width, height);

        /// <summary>The left position in a right-to-left menu: the mirror image of the usual one.</summary>
        internal int MirroredLeft(int menuWidth) => iconOnly ? height / 6 : menuWidth - height / 6 - Width;

        protected override AccessibleObject CreateAccessibilityInstance() => Folds ? new FoldAccess(this) : base.CreateAccessibilityInstance();
        private sealed class FoldAccess(MenuRow row) : ToolStripDropDownItemAccessibleObject(row)
        {
            public override AccessibleStates State => base.State | (row.Expanded ? AccessibleStates.Expanded : AccessibleStates.Collapsed);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var graphics = e.Graphics;
            bool hot = Selected && Enabled, contrast = SystemInformation.HighContrast;
            int Scale(int value) => Math.Max(1, (int)Math.Round(value * dpi / 96d));
            Color text = hot ? AppTheme.SelectedText : AppTheme.Text, quiet = contrast ? text : AppTheme.Muted;
            graphics.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            if (hot)
            {
                using var shape = AppTheme.Rounded(new Rectangle(0, 0, Width - 1, Height - 1), Scale(6));
                using var brush = new SolidBrush(AppTheme.Tint); graphics.FillPath(brush, shape);
            }
            Rectangle Mirror(Rectangle area) => Localizer.IsRtl ? area with { X = Width - area.Right } : area;
            Rectangle Center(int left, int size) => Mirror(new Rectangle(left, (Height - Scale(size)) / 2, Scale(size), Scale(size)));
            if (iconOnly) { UiIcons.Draw(graphics, Center((Width - Scale(17)) / 2, 17), icon, text); return; }
            UiIcons.Draw(graphics, Center(Scale(10), 16), icon, quiet);
            var flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis;
            if (Localizer.IsRtl) flags |= TextFormatFlags.Right;
            if (Tag is FolderRequest ? Localizer.ReadsRtl(title) : Localizer.IsRtl) flags |= TextFormatFlags.RightToLeft;
            int right = Width - Scale(Folds ? 10 : 4);
            if (Folds)
            {
                right -= Scale(16);
                var arrow = Center(right, 16);
                var state = graphics.Save();
                if (Expanded) { graphics.TranslateTransform(0, arrow.Top * 2 + arrow.Height); graphics.ScaleTransform(1, -1); }
                UiIcons.Draw(graphics, arrow, UiIcon.Chevron, quiet);
                graphics.Restore(state);
                if (detail.Length > 0)
                {
                    int size = TextRenderer.MeasureText(graphics, detail, AppTheme.FontFor(9f, dpi), Size.Empty, flags).Width + Scale(2);
                    right -= size + Scale(6);
                    TextRenderer.DrawText(graphics, detail, AppTheme.FontFor(9f, dpi), Mirror(new Rectangle(right, 0, size, Height)), quiet, flags);
                }
                right -= Scale(6);
            }
            int left = Scale(10 + 16 + 12);
            TextRenderer.DrawText(graphics, title, AppTheme.FontFor(command ? 9.75f : 10.5f, dpi), Mirror(new Rectangle(left, 0, Math.Max(1, right - left), Height)), text, flags);
        }
    }
}

/// <summary>Opens beside the row without taking focus and stays inside the screen when a group unfolds.</summary>
internal sealed class FolderPickerMenu : ContextMenuStrip
{
    private Rectangle row, screen;
    private bool folding;

    internal FolderPickerMenu() => AppTheme.Style(this);

    internal void Show(Rectangle row, Rectangle screen)
    {
        (this.row, this.screen) = (row, screen);
        Show(Position(GetPreferredSize(Size.Empty)), ToolStripDropDownDirection.BelowRight);
        Place();
    }

    // The native menu keeps the wide edge of its text column on the wrong side in this direction.
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);
        if (!Localizer.IsRtl) return;
        foreach (var row in Items.OfType<FolderMenu.MenuRow>()) SetItemLocation(row, new Point(row.MirroredLeft(Width), row.Bounds.Y));
    }

    internal void Place() { if (Visible) Location = Position(Size); }

    private Point Position(Size size)
    {
        int gap = Math.Max(1, (int)Math.Round(4 * DeviceDpi / 96d));
        int x = Localizer.IsRtl ? row.Right - size.Width : row.Left;
        int below = screen.Bottom - row.Bottom - gap, above = row.Top - gap - screen.Top;
        int y = size.Height <= below || below >= above ? row.Bottom + gap : row.Top - gap - size.Height;
        return new Point(Math.Clamp(x, screen.Left, Math.Max(screen.Left, screen.Right - size.Width)),
            Math.Clamp(y, screen.Top, Math.Max(screen.Top, screen.Bottom - size.Height)));
    }

    protected override void OnItemClicked(ToolStripItemClickedEventArgs e)
    {
        folding = e.ClickedItem is FolderMenu.MenuRow { Folds: true };
        base.OnItemClicked(e);
    }

    protected override void OnClosing(ToolStripDropDownClosingEventArgs e)
    {
        if (folding && e.CloseReason == ToolStripDropDownCloseReason.ItemClicked) e.Cancel = true;
        folding = false;
        base.OnClosing(e);
    }
}

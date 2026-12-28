using System.Drawing.Drawing2D;

namespace KlasorGecis;

internal static class AppTheme
{
    private static bool dark;
    private static int contrast;
    /// <summary>Raised on the UI thread after the Windows light/dark choice changed.</summary>
    internal static event Action? Changed;
    internal static bool Dark => dark && !SystemInformation.HighContrast;

    /// <summary>Follows the Windows app mode. Cheap enough to call when another window comes to the front.</summary>
    internal static void Refresh() => Use(WindowsUsesDark());

    internal static void Use(bool value)
    {
        // A contrast theme replaces the colors without touching the light/dark choice.
        int colors = SystemInformation.HighContrast ? HashCode.Combine(SystemColors.Window.ToArgb(), SystemColors.WindowText.ToArgb(), SystemColors.Highlight.ToArgb()) : 0;
        if (dark == value && contrast == colors) return;
        contrast = colors;
        // Native parts (title bars, scroll bars, lists) take their colors from the application mode.
        if (dark != value) { dark = value; Application.SetColorMode(value ? SystemColorMode.Dark : SystemColorMode.Classic); }
        Changed?.Invoke();
    }

    private static bool WindowsUsesDark()
    {
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is 0;
        }
        catch (Exception e) when (e is System.Security.SecurityException or IOException or UnauthorizedAccessException) { return false; }
    }

    private static Color Pick(Color contrast, int light, int night) => SystemInformation.HighContrast ? contrast
        : Color.FromArgb(unchecked((int)0xFF000000 | (dark ? night : light)));
    internal static Color Surface => Pick(SystemColors.Window, 0xFFFFFF, 0x1D1D20);
    internal static Color Canvas => Pick(SystemColors.Window, 0xF4F4F6, 0x27272B);
    internal static Color Text => Pick(SystemColors.WindowText, 0x131316, 0xF4F4F5);
    internal static Color Muted => Pick(SystemColors.WindowText, 0x5F6068, 0xB0B1BA);
    internal static Color Border => Pick(SystemColors.WindowText, 0xE0E0E4, 0x3B3B41);
    /// <summary>The outline of a window that floats over another program.</summary>
    internal static Color Edge => Pick(SystemColors.WindowText, 0xC6C6CD, 0x4D4D55);
    internal static Color ControlBorder => Pick(SystemColors.WindowText, 0x85858E, 0x7D7E88);
    internal static Color Primary => Pick(SystemColors.Highlight, 0x131316, 0xF4F4F5);
    internal static Color OnPrimary => Pick(SystemColors.HighlightText, 0xFFFFFF, 0x131316);
    /// <summary>The background under the pointer or the selected row.</summary>
    internal static Color Tint => Pick(SystemColors.Highlight, 0xEDEDF0, 0x303036);
    internal static Color SelectedText => Pick(SystemColors.HighlightText, 0x131316, 0xF4F4F5);
    internal static Color Danger => Pick(SystemColors.WindowText, 0xB3261E, 0xFF9D94);
    /// <summary>A control that cannot be used now, on the given background.</summary>
    internal static Color Faded(Color color, Color background) => SystemInformation.HighContrast ? SystemColors.GrayText
        : Color.FromArgb(Mix(color.R, background.R), Mix(color.G, background.G), Mix(color.B, background.B));
    private static int Mix(int color, int background) => (int)Math.Round(color * .45 + background * .55);

    /// <summary>Rounds a borderless window as Windows 11 does. Returns false where Windows cannot; the caller then draws an outline.</summary>
    internal static bool Round(nint window)
    {
        int corners = 2, edge = ColorTranslator.ToWin32(Edge);
        return DwmSetWindowAttribute(window, 33, ref corners, 4) == 0 && DwmSetWindowAttribute(window, 34, ref edge, 4) == 0;
    }

    internal static void TitleBar(Form form)
    {
        int night = Dark ? 1 : 0;
        if (form.IsHandleCreated) _ = DwmSetWindowAttribute(form.Handle, 20, ref night, 4);
    }
    [System.Runtime.InteropServices.DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(nint window, int attribute, ref int value, int size);

    private static readonly Dictionary<(string, float, FontStyle), Font> fonts = [];
    internal static Font FontFor(float size, FontStyle style = FontStyle.Regular)
    {
        lock (fonts)
        {
            var key = (Localizer.FontFamily, size, style);
            if (!fonts.TryGetValue(key, out var font)) fonts[key] = font = new Font(key.Item1, size, style);
            return font;
        }
    }
    /// <summary>The same text size on a screen whose scale can differ from the main screen.</summary>
    internal static Font FontFor(float size, int dpi)
    {
        lock (fonts)
        {
            var key = (Localizer.FontFamily, -size * dpi, FontStyle.Regular);
            if (!fonts.TryGetValue(key, out var font)) fonts[key] = font = new Font(key.Item1, size * dpi / 72f, FontStyle.Regular, GraphicsUnit.Pixel);
            return font;
        }
    }
    internal static Font Body => FontFor(9f);
    internal static Font Strong => FontFor(9f, FontStyle.Bold);
    internal static Font StrongFont(float size, GraphicsUnit unit) => Localizer.FontFamily == "Segoe UI"
        ? new Font("Segoe UI Semibold", size, FontStyle.Regular, unit) : new Font(Localizer.FontFamily, size, FontStyle.Bold, unit);
    internal static Font Small => FontFor(8.25f);
    internal static Font Heading => FontFor(17f);

    internal static void Style(ToolStripDropDown menu)
    {
        menu.Font = Body; menu.BackColor = Surface; menu.ForeColor = Text;
        menu.Renderer = new MenuRenderer();
        menu.HandleCreated += (_, _) => Round(menu.Handle);
        if (menu.IsHandleCreated) Round(menu.Handle);
    }

    /// <summary>Gives the rows of a small command menu one height.</summary>
    internal static void Space(ToolStripDropDown menu)
    {
        int pad = Math.Max(1, (int)Math.Round(7 * menu.DeviceDpi / 96d));
        foreach (var item in menu.Items.OfType<ToolStripMenuItem>()) item.Padding = new Padding(0, pad, 0, pad);
    }

    /// <summary>One character less, with an ellipsis; an emoji is never cut in half.</summary>
    internal static string Shorten(string text)
    {
        text = text.TrimEnd('…');
        int cut = Math.Max(0, text.Length - 1);
        if (cut > 0 && char.IsHighSurrogate(text[cut - 1])) cut--;
        return text[..cut].TrimEnd() + "…";
    }

    internal static GraphicsPath Rounded(RectangleF bounds, float radius)
    {
        float size = Math.Max(1, Math.Min(radius * 2, Math.Min(bounds.Width, bounds.Height)));
        var path = new GraphicsPath();
        path.AddArc(bounds.Left, bounds.Top, size, size, 180, 90);
        path.AddArc(bounds.Right - size, bounds.Top, size, size, 270, 90);
        path.AddArc(bounds.Right - size, bounds.Bottom - size, size, size, 0, 90);
        path.AddArc(bounds.Left, bounds.Bottom - size, size, size, 90, 90);
        path.CloseFigure(); return path;
    }

    private sealed class MenuRenderer : ToolStripProfessionalRenderer
    {
        internal MenuRenderer() : base(new MenuColors()) { RoundedEdges = true; }
        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? (e.Item.Selected ? SelectedText : Text) : Faded(Text, Surface);
            // The extra row height belongs above and below the text alike.
            e.TextRectangle = e.TextRectangle with { Y = 0, Height = e.Item.Height };
            e.TextFormat = e.TextFormat & ~(TextFormatFlags.WordBreak | TextFormatFlags.Bottom) | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter;
            base.OnRenderItemText(e);
        }
        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (SystemInformation.HighContrast) { base.OnRenderMenuItemBackground(e); return; }
            if (e.Item.Selected && e.Item.Enabled)
            {
                e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
                using var path = Rounded(new Rectangle(3, 1, Math.Max(1, e.Item.Width - 6), Math.Max(1, e.Item.Height - 2)), 5);
                using var brush = new SolidBrush(Tint); e.Graphics.FillPath(brush, path);
            }
        }
        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            // A bounded popup can be narrower than DropDownMenu's measured text
            // columns. Keep its submenu arrow inside the actual row as well.
            if (e.Item is { } item)
            {
                var arrow = e.ArrowRectangle;
                int inset = Math.Max(3, (int)Math.Round(6 * (item.Owner?.DeviceDpi ?? 96) / 96d));
                if (arrow.Right > item.Width - inset)
                {
                    arrow.X = Math.Max(0, item.Width - inset - arrow.Width);
                    e.ArrowRectangle = arrow;
                }
                if (arrow.Left < inset) { arrow.X = inset; e.ArrowRectangle = arrow; }
                e.ArrowColor = item.Enabled ? item.Selected ? SelectedText : Text : Faded(Text, Surface);
            }
            base.OnRenderArrow(e);
        }
        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int edge = Math.Max(1, (int)Math.Round(12 * (e.ToolStrip?.DeviceDpi ?? 96) / 96d)), width = e.ToolStrip?.Width ?? e.Item.Width;
            using var pen = new Pen(Border);
            e.Graphics.DrawLine(pen, edge - e.Item.Bounds.X, e.Item.Height / 2, width - edge - e.Item.Bounds.X, e.Item.Height / 2);
        }
        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            int size = Math.Max(12, (int)Math.Round(16 * (e.ToolStrip?.DeviceDpi ?? 96) / 96d));
            var area = e.ImageRectangle;
            UiIcons.Draw(e.Graphics, new Rectangle(area.X + (area.Width - size) / 2, (e.Item.Height - size) / 2, size, size), UiIcon.Check,
                e.Item.Selected ? SelectedText : Text);
        }
    }
    private sealed class MenuColors : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground => Surface;
        public override Color ImageMarginGradientBegin => Surface;
        public override Color ImageMarginGradientMiddle => Surface;
        public override Color ImageMarginGradientEnd => Surface;
        public override Color MenuBorder => Edge;
        public override Color MenuItemBorder => Tint;
        public override Color MenuItemSelected => Tint;
        public override Color MenuItemSelectedGradientBegin => Tint;
        public override Color MenuItemSelectedGradientEnd => Tint;
        public override Color ButtonSelectedGradientBegin => Tint;
        public override Color ButtonSelectedGradientMiddle => Tint;
        public override Color ButtonSelectedGradientEnd => Tint;
        public override Color ButtonCheckedGradientBegin => Tint;
        public override Color ButtonCheckedGradientMiddle => Tint;
        public override Color ButtonCheckedGradientEnd => Tint;
        public override Color CheckBackground => Tint;
        public override Color CheckSelectedBackground => Tint;
        public override Color SeparatorDark => Border;
        public override Color SeparatorLight => Surface;
    }
}

/// <summary>
/// One look for every button outside the row: framed, primary, an icon or an underlined word.
/// The flat style of Windows Forms draws square corners in light mode and round ones in dark mode.
/// </summary>
internal sealed class ThemeButton : Button
{
    internal enum Look { Framed, Primary, Icon, Link }
    private readonly Look look;
    private readonly UiIcon icon;
    private bool hot;

    internal ThemeButton(Look look = Look.Framed, UiIcon icon = default)
    {
        this.look = look; this.icon = icon;
        BackColor = AppTheme.Surface; ForeColor = look == Look.Primary ? AppTheme.OnPrimary : AppTheme.Text;
        Font = look == Look.Primary ? AppTheme.Strong : AppTheme.Body;
        Cursor = Cursors.Hand; UseVisualStyleBackColor = false; FlatStyle = FlatStyle.Flat;
        SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }
    protected override void OnMouseEnter(EventArgs e) { hot = true; Invalidate(); base.OnMouseEnter(e); }
    protected override void OnMouseLeave(EventArgs e) { hot = false; Invalidate(); base.OnMouseLeave(e); }
    protected override void OnEnabledChanged(EventArgs e) { base.OnEnabledChanged(e); Invalidate(); }
    public override Size GetPreferredSize(Size proposed)
    {
        if (look == Look.Icon) return Size;
        var text = TextRenderer.MeasureText(Text, Font, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        int Scale(int value) => value * DeviceDpi / 96;
        return look == Look.Link ? new Size(text.Width + Scale(4) * 2, text.Height + Scale(4) * 2)
            : new Size(Math.Max(MinimumSize.Width, text.Width + Scale(14) * 2), Math.Max(MinimumSize.Height, text.Height + Scale(7) * 2));
    }
    protected override void OnPaint(PaintEventArgs e)
    {
        var graphics = e.Graphics; graphics.Clear(Parent?.BackColor ?? BackColor);
        graphics.SmoothingMode = SmoothingMode.AntiAlias;
        bool over = hot && Enabled, framed = look is Look.Framed or Look.Primary;
        Color fill = look == Look.Primary ? AppTheme.Primary : over ? AppTheme.Dark ? AppTheme.Border : AppTheme.Tint : framed ? AppTheme.Surface : Color.Empty;
        Color text = look != Look.Primary && over ? AppTheme.SelectedText : ForeColor;
        if (!Enabled) text = AppTheme.Faded(text, AppTheme.Surface);
        if (!fill.IsEmpty)
        {
            using var shape = AppTheme.Rounded(new RectangleF(.5f, .5f, Width - 1.5f, Height - 1.5f), 6 * DeviceDpi / 96f);
            using var brush = new SolidBrush(fill); graphics.FillPath(brush, shape);
            if (framed)
            {
                Color edge = look == Look.Primary ? AppTheme.Primary : AppTheme.ControlBorder;
                using var pen = new Pen(Enabled ? edge : AppTheme.Faded(edge, AppTheme.Surface)); graphics.DrawPath(pen, shape);
            }
        }
        if (look == Look.Icon)
        {
            int size = 16 * DeviceDpi / 96;
            UiIcons.Draw(graphics, new Rectangle((Width - size) / 2, (Height - size) / 2, size, size), icon, text);
        }
        else
        {
            var flags = TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
            if (Localizer.IsRtl) flags |= TextFormatFlags.RightToLeft;
            if (look == Look.Link) { using var underlined = new Font(Font, FontStyle.Underline); TextRenderer.DrawText(graphics, Text, underlined, ClientRectangle, text, flags); }
            else TextRenderer.DrawText(graphics, Text, Font, Rectangle.Inflate(ClientRectangle, -4 * DeviceDpi / 96, 0), text, flags);
        }
        if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(graphics, Rectangle.Inflate(ClientRectangle, -3, -3), text, fill.IsEmpty ? BackColor : fill);
    }
}

internal enum UiIcon { Folder, Tab, Go, Star, StarFilled, Clock, Settings, Check, Chevron, Back, Warning, More }

internal static class UiIcons
{
    /// <summary>An arrow in a right-to-left interface points the other way.</summary>
    internal static void DrawMirrored(Graphics graphics, Rectangle bounds, UiIcon icon, Color color)
    {
        var state = graphics.Save();
        graphics.TranslateTransform(bounds.Left * 2 + bounds.Width, 0); graphics.ScaleTransform(-1, 1);
        Draw(graphics, bounds, icon, color);
        graphics.Restore(state);
    }

    internal static void Draw(Graphics graphics, Rectangle bounds, UiIcon icon, Color color)
    {
        var state = graphics.Save();
        try
        {
            graphics.SmoothingMode = SmoothingMode.AntiAlias;
            // Without the half pixel a thin line spreads over two rows and turns gray.
            graphics.PixelOffsetMode = PixelOffsetMode.Half;
            graphics.TranslateTransform(bounds.X, bounds.Y);
            graphics.ScaleTransform(bounds.Width / 24f, bounds.Height / 24f);
            using var pen = new Pen(color, 1.7f) { LineJoin = LineJoin.Round, StartCap = LineCap.Round, EndCap = LineCap.Round };
            void Lines(params PointF[] points) => graphics.DrawLines(pen, points);
            void Shape(params PointF[] points) => graphics.DrawPolygon(pen, points);
            switch (icon)
            {
                case UiIcon.Folder:
                    Shape(new(3, 6), new(4, 5), new(8.5f, 5), new(10.5f, 7.5f), new(20, 7.5f), new(21, 8.5f), new(21, 18.5f), new(20, 19.5f), new(4, 19.5f), new(3, 18.5f)); break;
                case UiIcon.Tab:
                    Shape(new(3, 19), new(3, 6.5f), new(4.5f, 5), new(11, 5), new(13, 9), new(19.5f, 9), new(21, 10.5f), new(21, 19)); graphics.DrawLine(pen, 3, 9, 13, 9); break;
                case UiIcon.Go: graphics.DrawLine(pen, 4, 12, 19, 12); Lines(new(13, 6), new(19, 12), new(13, 18)); break;
                case UiIcon.Star:
                case UiIcon.StarFilled:
                    PointF[] star = [new(12, 3.6f), new(14.6f, 8.9f), new(20.4f, 9.7f), new(16.2f, 13.8f), new(17.2f, 19.6f), new(12, 16.9f), new(6.8f, 19.6f), new(7.8f, 13.8f), new(3.6f, 9.7f), new(9.4f, 8.9f)];
                    if (icon == UiIcon.StarFilled) { using var brush = new SolidBrush(color); graphics.FillPolygon(brush, star); }
                    Shape(star); break;
                case UiIcon.Clock:
                    graphics.DrawEllipse(pen, 3.5f, 3.5f, 17, 17); Lines(new(12, 7.5f), new(12, 12), new(15, 14)); break;
                case UiIcon.Settings:
                    graphics.DrawEllipse(pen, 9, 9, 6, 6);
                    for (int i = 0; i < 8; i++) { double a = i * Math.PI / 4; graphics.DrawLine(pen, 12 + 6 * (float)Math.Cos(a), 12 + 6 * (float)Math.Sin(a), 12 + 9 * (float)Math.Cos(a), 12 + 9 * (float)Math.Sin(a)); }
                    break;
                case UiIcon.Check: Lines(new(5, 12.5f), new(9.5f, 17), new(19, 7.5f)); break;
                case UiIcon.Chevron: Lines(new(6, 9.5f), new(12, 15.5f), new(18, 9.5f)); break;
                case UiIcon.Back:
                    Lines(new(9, 6), new(4.5f, 10.5f), new(9, 15)); graphics.DrawLine(pen, 5, 10.5f, 14, 10.5f);
                    graphics.DrawArc(pen, 9, 10.5f, 10, 10, -90, 180); graphics.DrawLine(pen, 14, 20.5f, 12, 20.5f); break;
                case UiIcon.Warning:
                    Shape(new(12, 4), new(21, 20), new(3, 20)); graphics.DrawLine(pen, 12, 10, 12, 14.5f); graphics.DrawLine(pen, 12, 17, 12, 17.4f); break;
                case UiIcon.More:
                    using (var dot = new SolidBrush(color)) for (int x = 5; x <= 19; x += 7) graphics.FillEllipse(dot, x - 1.9f, 10.1f, 3.8f, 3.8f);
                    break;
            }
        }
        finally { graphics.Restore(state); }
    }
}

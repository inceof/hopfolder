using System.Drawing;

namespace KlasorGecis;

internal static class CoreRules
{
    public static bool TryNormalizePath(string? raw, out string path)
    {
        path = "";
        if (string.IsNullOrEmpty(raw) || raw.Any(char.IsControl)) return false;
        string candidate = raw;
        if (raw.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri) || !uri.IsFile ||
                uri.Query.Length != 0 || uri.Fragment.Length != 0) return false;
            candidate = uri.LocalPath;
        }
        if (candidate.StartsWith(@"\\.\", StringComparison.Ordinal) ||
            candidate.StartsWith(@"\\?\", StringComparison.Ordinal)) return false;
        bool drive = candidate.Length >= 3 && char.IsAsciiLetter(candidate[0]) &&
                     candidate[1] == ':' && (candidate[2] == '\\' || candidate[2] == '/');
        bool unc = candidate.StartsWith(@"\\", StringComparison.Ordinal) &&
                   candidate[2..].Split('\\', StringSplitOptions.RemoveEmptyEntries).Length >= 2;
        if (!drive && !unc) return false;
        if (candidate.Any(c => char.IsControl(c) || c is '*' or '?' or '"' or '<' or '>' or '|') ||
            candidate[(drive ? 2 : 0)..].Contains(':')) return false;
        try
        {
            var normalized = Path.GetFullPath(candidate);
            // A legacy DOS device name such as C:\NUL normalizes into the device namespace.
            if (normalized.StartsWith(@"\\.\", StringComparison.Ordinal) ||
                normalized.StartsWith(@"\\?\", StringComparison.Ordinal)) return false;
            var root = Path.GetPathRoot(normalized)!;
            path = normalized.TrimEnd('\\', '/');
            if (path.Length < root.Length) path = root;
            return true;
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
        { return false; }
    }

    /// <summary>
    /// Sizes the row with its own window scale: a DPI-unaware dialog reports 96 on any monitor.
    /// The row learns another monitor's scale only by moving there, so it may be placed twice.
    /// </summary>
    internal static void AttachBar(Rectangle dialog, Rectangle workingArea, Func<int> barDpi,
        Func<int, int, (int Anchor, int Width)> measure, Action<Rectangle> attach)
    {
        int dpi = barDpi();
        attach(Place(dpi));
        int moved = barDpi();
        if (moved != dpi) attach(Place(moved));
        Rectangle Place(int scale)
        {
            var (anchor, width) = measure(scale, BarLimit(dialog, workingArea, scale));
            return PlaceBar(dialog, workingArea, scale, anchor, width);
        }
    }

    /// <summary>The widest row: never wider than 500 or than its dialog, but always room for one folder.</summary>
    internal static int BarLimit(Rectangle dialog, Rectangle workingArea, int dpi)
    {
        float scale = Math.Clamp(dpi, 96, 768) / 96f;
        int width = Math.Clamp(dialog.Width, (int)Math.Round(240 * scale), (int)Math.Round(500 * scale));
        return Math.Max(1, Math.Min(width, workingArea.Width - BarMargin(workingArea, scale) * 2));
    }

    private static int BarMargin(Rectangle workingArea, float scale) =>
        Math.Min((int)Math.Round(8 * scale), Math.Max(0, (workingArea.Width - 1) / 2));

    /// <summary>
    /// Centers the row by its usual width, so its left edge stays put when a button is added at the end.
    /// </summary>
    public static Rectangle PlaceBar(Rectangle dialog, Rectangle workingArea, int dpi, int anchor, int width)
    {
        if (workingArea.Width <= 0 || workingArea.Height <= 0) return Rectangle.Empty;
        float scale = Math.Clamp(dpi, 96, 768) / 96f;
        int margin = BarMargin(workingArea, scale);
        width = Math.Min(width, workingArea.Width - margin * 2);
        int height = Math.Min((int)Math.Round(40 * scale), workingArea.Height);
        int gap = (int)Math.Round(4 * scale);
        int start = Localizer.IsRtl ? dialog.Left + (dialog.Width + anchor) / 2 - width : dialog.Left + (dialog.Width - anchor) / 2;
        int x = Math.Clamp(start, workingArea.Left + margin, workingArea.Right - margin - width);
        int y = dialog.Bottom + gap;
        if (y + height > workingArea.Bottom)
            y = dialog.Top - gap - height;
        // A dialog that fills the screen leaves no room outside: the row then sits on its title bar,
        // between the title and the close button, instead of over the file name and Save.
        y = Math.Clamp(y, workingArea.Top, workingArea.Bottom - height);
        return new Rectangle(x, y, width, height);
    }
}

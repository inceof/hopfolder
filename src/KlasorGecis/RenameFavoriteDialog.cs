namespace KlasorGecis;

internal sealed class RenameFavoriteDialog : Form
{
    internal RenameFavoriteDialog(FavoriteFolder favorite, Func<string, string?> apply)
    {
        Text = Localizer.T("Adını değiştir"); Name = "KlasorGecisRenameFavorite";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = ShowInTaskbar = false;
        StartPosition = FormStartPosition.CenterParent;
        SuspendLayout();
        AutoScaleDimensions = new SizeF(96, 96); AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(400, 196);
        BackColor = AppTheme.Surface; ForeColor = AppTheme.Text; Font = AppTheme.Body;
        var label = new Label { Text = Localizer.T("Favorinin adı"), Font = AppTheme.Strong, Bounds = new Rectangle(17, 16, 366, 20) };
        var entry = new TextBox { Name = "FavoriteName", Text = favorite.DisplayName, AccessibleName = Localizer.T("Favorinin adı"),
            Bounds = new Rectangle(9, 7, 340, 18), MaxLength = 200, BorderStyle = BorderStyle.None, BackColor = AppTheme.Canvas, ForeColor = AppTheme.Text };
        // A borderless field in a frame: the text gets the same distance to all sides.
        var frame = new Panel { Bounds = new Rectangle(20, 40, 360, 32), BorderStyle = BorderStyle.FixedSingle, BackColor = AppTheme.Canvas };
        frame.Controls.Add(entry);
        var path = new Label { Name = "Data_FavoritePath", UseMnemonic = false, Text = favorite.Path, ForeColor = AppTheme.Muted, AutoEllipsis = true, Bounds = new Rectangle(17, 77, 366, 20) };
        var status = new Label { ForeColor = AppTheme.Muted, Bounds = new Rectangle(17, 98, 366, 38), Text = Localizer.T("Klasörün kendi adı değişmez.") };
        var save = new ThemeButton(ThemeButton.Look.Primary) { Name = "SaveFavoriteName", Text = Localizer.T("Kaydet"), Bounds = new Rectangle(184, 144, 94, 34) };
        save.Click += (_, _) =>
        {
            if (apply(entry.Text) is { } error) { status.ForeColor = AppTheme.Danger; status.Text = error; entry.Select(); return; }
            DialogResult = DialogResult.OK; Close();
        };
        var cancel = new ThemeButton { Text = Localizer.T("İptal"), DialogResult = DialogResult.Cancel, Bounds = new Rectangle(286, 144, 94, 34) };
        AcceptButton = save; CancelButton = cancel;
        Controls.AddRange([label, frame, path, status, save, cancel]);
        ResumeLayout(true);
        Localizer.ApplyOrientation(this);
        HandleCreated += (_, _) => AppTheme.TitleBar(this);
        Shown += (_, _) => { entry.Focus(); entry.SelectAll(); };
    }
}

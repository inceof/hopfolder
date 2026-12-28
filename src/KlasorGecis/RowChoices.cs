namespace KlasorGecis;

/// <summary>One folder as it is named in the row and in the menu.</summary>
internal sealed record FolderChoice(FolderRequest Request, string Name)
{
    internal string Path => Request.Path;
    internal UiIcon Icon => Request.Origin switch
    {
        FolderOrigin.Favorite => UiIcon.StarFilled, FolderOrigin.Recent => UiIcon.Clock, FolderOrigin.ExplorerTab => UiIcon.Tab, _ => UiIcon.Folder
    };

    internal static FolderChoice Open(FolderLocation folder) => new(FolderRequest.Explorer(folder),
        string.IsNullOrWhiteSpace(folder.DisplayName) ? NameOf(folder.Path) : folder.DisplayName);
    internal static FolderChoice? Saved(FolderOrigin origin, string path, string? name = null) =>
        FolderRequest.Saved(origin, path) is { } request ? new(request, string.IsNullOrWhiteSpace(name) ? NameOf(path) : name) : null;

    internal static string NameOf(string path) =>
        System.IO.Path.GetFileName(path.TrimEnd('\\')) is { Length: > 0 } name ? name : path;

    /// <summary>Folders with the same name get the name of the folder above; full paths stay in the tooltip.</summary>
    internal static string[] Labels(IReadOnlyList<FolderChoice> choices)
    {
        string Parent(FolderChoice choice) => System.IO.Path.GetDirectoryName(choice.Path) is { Length: > 0 } above ? above : choice.Path;
        bool Same(string a, string b) => string.Equals(a, b, StringComparison.CurrentCultureIgnoreCase);
        return choices.Select(choice =>
        {
            var twins = choices.Where(c => Same(c.Name, choice.Name) && !Same(c.Path, choice.Path)).ToArray();
            if (twins.Length == 0) return choice.Name;
            string above = NameOf(Parent(choice));
            return $"{choice.Name} ({(twins.Any(c => Same(NameOf(Parent(c)), above)) ? Parent(choice) : above)})";
        }).ToArray();
    }
}

/// <summary>Chooses the folders that can be reached with one click.</summary>
internal static class RowChoices
{
    internal static IReadOnlyList<FolderChoice> Build(IReadOnlyList<FolderLocation> open, IReadOnlyList<FolderLocation> tabs,
        IReadOnlyList<FavoriteFolder> favorites, IReadOnlyList<RecentFolder> recent)
    {
        var row = new List<FolderChoice>(3);
        bool Free(string path) => !row.Any(c => string.Equals(c.Path, path, StringComparison.OrdinalIgnoreCase));
        void Add(IEnumerable<FolderChoice?> choices)
        {
            if (choices.FirstOrDefault(c => c is not null && Free(c.Path)) is { } choice) row.Add(choice);
        }
        var windows = open.Select(FolderChoice.Open).ToArray();
        var stars = favorites.Select(f => FolderChoice.Saved(FolderOrigin.Favorite, f.Path, f.DisplayName)).ToArray();
        if (windows.Length == 0)
        {
            // Without Explorer the saved folders are the only ones worth a button; a background
            // tab alone never makes the row appear.
            var saved = stars.Concat(recent.Select(r => FolderChoice.Saved(FolderOrigin.Recent, r.Path))).ToArray();
            for (int i = 0; i < 3; i++) Add(saved);
            return row;
        }
        var others = windows.Concat(tabs.Select(t => FolderChoice.Saved(FolderOrigin.ExplorerTab, t.Path, t.DisplayName))).ToArray();
        row.Add(windows[0]);
        Add(others);
        Add(stars.Concat(others));
        return row;
    }
}

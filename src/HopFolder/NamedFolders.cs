using System.Runtime.InteropServices;

namespace HopFolder;

/// <summary>
/// File dialogs show only a name, not a path, for the personal folders of Windows, such as
/// Documents or Downloads. This list turns that name back into the folder's path.
/// </summary>
internal static class NamedFolders
{
    private static readonly Guid[] Ids =
    [
        new("B4BFCC3A-DB2C-424C-B029-7FE99A87C641"), // Desktop
        new("FDD39AD0-238F-46AF-ADB4-6C85480369C7"), // Documents
        new("374DE290-123F-4565-9164-39C4925E467B"), // Downloads
        new("4BD8D571-6D19-48D3-BE97-422220080E43"), // Music
        new("33E28130-4E1E-4676-835A-98395C3BC3BB"), // Pictures
        new("18989B1D-99B5-455B-841C-AB7C74E4DDFC"), // Videos
        new("5E6C858F-0E22-4760-9AFE-EA3317B67173"), // the person's own folder
    ];
    private static (string Name, string Path)[] _all = [];
    private static int _loading;

    /// <summary>Reads the names away from the UI thread: a folder may be on a network that never answers.</summary>
    internal static void Refresh()
    {
        if (Interlocked.Exchange(ref _loading, 1) != 0) return;
        Task.Run(() =>
        {
            try { Load(); }
            catch (Exception e) { Diagnostics.WriteError("named-folders", "load", e); }
            finally { Volatile.Write(ref _loading, 0); }
        });
    }

    internal static void Load() => Volatile.Write(ref _all, Ids.SelectMany(Read).Distinct().ToArray());

    internal static string? Find(string name) => Find(name, Volatile.Read(ref _all));

    /// <summary>A name that belongs to two different folders proves neither of them.</summary>
    internal static string? Find(string name, IEnumerable<(string Name, string Path)> all)
    {
        var paths = all.Where(f => f.Name == name).Select(f => f.Path).Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToArray();
        return paths.Length == 1 ? paths[0] : null;
    }

    // Windows can know a folder by the name of its place in the shell and by the name of its path.
    private static IEnumerable<(string, string)> Read(Guid id)
    {
        nint text = 0, place = 0, file = 0;
        try
        {
            if (SHGetKnownFolderPath(id, 0x4000, 0, out text) != 0 ||
                !CoreRules.TryNormalizePath(Marshal.PtrToStringUni(text), out var path)) return [];
            var names = new List<(string, string)>();
            if (SHGetKnownFolderIDList(id, 0x4000, 0, out place) == 0 && Name(place) is { } first) names.Add((first, path));
            if (SHParseDisplayName(path, 0, out file, 0, out _) == 0 && Name(file) is { } second) names.Add((second, path));
            return names;
        }
        finally { Marshal.FreeCoTaskMem(text); Marshal.FreeCoTaskMem(place); Marshal.FreeCoTaskMem(file); }
    }

    private static string? Name(nint item)
    {
        if (SHGetNameFromIDList(item, 0, out nint text) != 0) return null;
        try { return Marshal.PtrToStringUni(text) is { Length: > 0 } name ? name : null; }
        finally { Marshal.FreeCoTaskMem(text); }
    }

    [DllImport("shell32.dll")] private static extern int SHGetKnownFolderPath(in Guid id, uint flags, nint token, out nint path);
    [DllImport("shell32.dll")] private static extern int SHGetKnownFolderIDList(in Guid id, uint flags, nint token, out nint item);
    [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern int SHParseDisplayName(string name, nint context, out nint item, uint query, out uint attributes);
    [DllImport("shell32.dll")] private static extern int SHGetNameFromIDList(nint item, uint form, out nint name);
}

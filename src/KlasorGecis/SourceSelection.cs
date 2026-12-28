namespace KlasorGecis;

internal static class SourceSelection
{
    internal static bool IsLive(FolderLocation source) =>
        Native.IsWindow(source.WindowHandle) && Native.IsWindowVisible(source.WindowHandle) &&
        Native.GetWindowThreadProcessId(source.WindowHandle, out var pid) != 0 && pid == source.ProcessId;

    internal static IReadOnlyList<FolderLocation> Order(IEnumerable<FolderLocation> folders,
        IReadOnlyDictionary<nint, (long Order, long ObservedAt)> recency, Func<FolderLocation, bool> isLive) =>
        folders.Where(isLive).OrderByDescending(f => recency.TryGetValue(f.WindowHandle, out var visit)
            ? visit.Order : long.MinValue).ToArray();

    /// <summary>Folders reachable only through a tab that is not in front.</summary>
    internal static IReadOnlyList<FolderLocation> OtherTabs(IEnumerable<FolderLocation> tabs, IReadOnlyList<FolderLocation> open) =>
        tabs.ExceptBy(open.Select(f => f.Path), f => f.Path, StringComparer.OrdinalIgnoreCase).ToArray();

    internal static IReadOnlyList<nint> PreferredWindows(IReadOnlyDictionary<nint, (long Order, long ObservedAt)> recency) =>
        recency.OrderByDescending(visit => visit.Value.Order).Select(visit => visit.Key).ToArray();

    // A navigation reads one window; the other windows remain available in the menu.
    internal static IReadOnlyList<FolderLocation> Merge(IReadOnlyList<FolderLocation> folders, FolderLocation fresh) =>
        folders.Any(f => f.WindowHandle == fresh.WindowHandle)
            ? folders.Select(f => f.WindowHandle == fresh.WindowHandle ? fresh : f).ToArray() : [.. folders, fresh];

    /// <summary>Always reads after this call; every Explorer window only when the wanted one is inconclusive.</summary>
    internal static async Task<(IReadOnlyList<FolderLocation> Folders, bool Complete)> ReadFreshAsync(IExplorerSource source,
        IReadOnlyList<nint> windows, Func<FolderLocation, bool> isLive, CancellationToken token)
    {
        var single = await source.GetFreshFolderAsync(windows, token);
        return single is not null && isLive(single) ? ([single], false) : (await source.GetFreshFoldersAsync(token), true);
    }

    // A menu choice means this exact folder, never a different tab or an MRU fallback.
    internal static FolderLocation? Resolve(FolderLocation chosen, IEnumerable<FolderLocation> fresh) =>
        fresh.FirstOrDefault(f => f.WindowHandle == chosen.WindowHandle && f.ProcessId == chosen.ProcessId &&
            string.Equals(f.Path, chosen.Path, StringComparison.OrdinalIgnoreCase));
}

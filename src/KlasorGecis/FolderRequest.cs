namespace KlasorGecis;

internal enum FolderOrigin { OpenExplorer, Favorite, Recent, Previous, ExplorerTab }
internal sealed record FolderRequest(FolderOrigin Origin, string Path, FolderLocation? ExplorerSource = null)
{
    internal static FolderRequest Explorer(FolderLocation source) => new(FolderOrigin.OpenExplorer, source.Path, source);
    internal static FolderRequest? Saved(FolderOrigin origin, string path) => origin != FolderOrigin.OpenExplorer &&
        CoreRules.TryNormalizePath(path, out var normalized) ? new(origin, normalized) : null;
}

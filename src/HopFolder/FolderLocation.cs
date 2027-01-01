namespace HopFolder;

internal sealed record FolderLocation(
    nint WindowHandle,
    uint ProcessId,
    string Path,
    string DisplayName);

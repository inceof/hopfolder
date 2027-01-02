namespace HopFolder;

internal sealed record AppSettingsState(bool Enabled, bool Automatic, bool History, bool Startup,
    bool AutomaticAvailable, ShortcutBinding Shortcut, FavoriteFolder[] Favorites, int RecentCount,
    FolderLocation? CurrentFolder, string? Warning, string Language = "tr",
    bool UpdateCheck = true, Version? NewVersion = null);

/// <summary>The existing application owns settings, persistence, and shortcut registration.</summary>
internal interface IAppSettings
{
    AppSettingsState ReadSettings();
    string? SetEnabled(bool value);
    string? SetAutomatic(bool value);
    string? SetHistory(bool value);
    string? SetStartup(bool value);
    string? SetUpdateCheck(bool value);
    void OpenDownloadPage();
    string? SetShortcut(ShortcutBinding value);
    string? ClearHistory();
    string? AddCurrentFavorite();
    string? AddFavoriteFolder(string path);
    string? RenameFavorite(string path, string displayName);
    string? MoveFavorite(string path, int offset);
    string? RemoveFavorite(string path);
    string? SetLanguage(string code);
    bool IsElevated { get; }
    void OpenDiagnostics();
    void RestartElevated();
}

/// <summary>Isolates the existing startup writer's bool/error contract from UI feedback.</summary>
internal sealed class StartupSettingAction(Func<bool> read, Func<bool, (bool Saved, string? Error)> write)
{
    internal string? Apply(bool value)
    {
        if (read() == value) return null;
        var result = write(value);
        return result.Saved ? null : string.IsNullOrWhiteSpace(result.Error)
            ? Localizer.T("Windows başlangıç ayarı kaydedilemedi; önceki durumu kontrol edin.") : result.Error;
    }
}

using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace HopFolder;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        AppTheme.Refresh();
        if (!ProfilePaths.TryParse(args, out var profile, out var profileError) || !ProfilePaths.Select(profile, out profileError))
        {
            MessageBox.Show(profileError, "HopFolder", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        Localizer.SetCurrent(new PreferencesStore(Path.Combine(ProfilePaths.DirectoryPath, "folders.json")).Current.Language);
        // The name used up to 0.6.0, so that an older version and this one never run side by side.
        using var single = new Mutex(true, @"Local\KlasorGecis.UserSession", out bool first);
        bool ownsMutex = first;
        if (!first && profile.ReplaceInstance)
        {
            try { ownsMutex = single.WaitOne(TimeSpan.FromSeconds(20)); }
            catch (AbandonedMutexException) { ownsMutex = true; }
        }
        if (!ownsMutex)
        {
            MessageBox.Show(Localizer.T("HopFolder zaten çalışıyor. Bildirim alanındaki klasör simgesini kullanabilirsiniz."),
                "HopFolder", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        try
        {
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += (_, e) => Diagnostics.WriteError("ui-exception", "message-loop", e.Exception);
            AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            {
                if (e.ExceptionObject is Exception error) Diagnostics.WriteError("unhandled", "app-domain", error);
                else Diagnostics.Write("unhandled", e.ExceptionObject.GetType().Name);
            };
            bool firstRun = FirstRun.Prepare(ProfilePaths.DirectoryPath, CultureInfo.CurrentUICulture);
            using var context = new FolderAppContext(firstRun: firstRun,
                updates: new UpdateCheck(Path.Combine(ProfilePaths.DirectoryPath, "update.json"), UpdateCheck.Installed));
            Application.Run(context);
        }
        finally { single.ReleaseMutex(); }
    }
}

internal static class Diagnostics
{
    private static readonly object Gate = new();
    private static string? lastError, lastErrorAction;
    private static int repeats;
    private static DateTimeOffset lastRepeat;
    internal static string DirectoryPath => ProfilePaths.DirectoryPath;
    internal static string LogPath => Path.Combine(DirectoryPath, "activity.log");

    /// <summary>
    /// Records why an operation failed: step, exception types, codes and own method names.
    /// Exception messages are never written because they can contain folder and file names.
    /// </summary>
    internal static void WriteError(string action, string step, Exception error)
    {
        string text = "step=" + step + "; type=" + error.GetType().Name + "; hresult=0x" + error.HResult.ToString("X8");
        if (error.InnerException is { } inner) text += "; inner=" + inner.GetType().Name + "/0x" + inner.HResult.ToString("X8");
        // Win32Exception reports the same generic HRESULT for every operating-system error.
        if ((error as Win32Exception ?? error.InnerException as Win32Exception) is { } native) text += "; native=" + native.NativeErrorCode;
        string methods = string.Join("<", new StackTrace(error, false).GetFrames().Select(OwnMethod).OfType<string>().Take(6));
        if (methods.Length > 0) text += "; at=" + methods;
        lock (Gate)
        {
            if (lastErrorAction == action && lastError == text) { repeats++; lastRepeat = DateTimeOffset.UtcNow; return; }
            if (Append(action, text)) { lastErrorAction = action; lastError = text; }
        }
    }

    private static string? OwnMethod(StackFrame frame)
    {
        if (frame.GetMethod() is not { DeclaringType: { } type } method ||
            type.Namespace is { } space && (space.StartsWith("System", StringComparison.Ordinal) || space.StartsWith("Microsoft", StringComparison.Ordinal))) return null;
        // Compiler-generated async and lambda names carry the original method as <Name>.
        string name = method.Name;
        var original = Regex.Match(name == "MoveNext" ? type.Name : name, @"<(\w+)>");
        if (original.Success) name = original.Groups[1].Value;
        while (type.Name.StartsWith('<') && type.DeclaringType is { } outer) type = outer;
        return type.Name + "." + name;
    }

    /// <summary>Writes the repetitions counted so far, for a person about to read the log.</summary>
    internal static void Flush()
    {
        lock (Gate)
        {
            if (repeats == 0) return;
            try { File.AppendAllText(LogPath, Repeated(), Encoding.UTF8); repeats = 0; }
            catch { /* The count stays for the next write. */ }
        }
    }

    private static string Repeated() => repeats == 0 ? "" :
        $"{lastRepeat:O} repeated action={lastErrorAction}; times={repeats}{Environment.NewLine}";

    internal static void Write(string action, string message) => Append(action, message);

    private static bool Append(string action, string message)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(DirectoryPath);
                if (File.Exists(LogPath) && new FileInfo(LogPath).Length > 256 * 1024)
                    File.Move(LogPath, LogPath + ".previous", true);
                // No typed filename, clipboard or file contents are logged.
                File.AppendAllText(LogPath, Repeated() + $"{DateTimeOffset.UtcNow:O} {action} {message.Replace('\r', ' ').Replace('\n', ' ')}{Environment.NewLine}", Encoding.UTF8);
                repeats = 0; lastError = lastErrorAction = null;
                return true;
            }
        }
        catch { return false; /* A failed diagnostic must not block the person's dialog. */ }
    }
}

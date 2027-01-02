using System.Text.Json;
using System.Text.RegularExpressions;

namespace HopFolder;

/// <summary>
/// Asks GitHub at most once a day whether a newer release exists. This is the only internet access
/// of the application. Nothing is downloaded or installed, and the request carries no personal data.
/// </summary>
internal sealed partial class UpdateCheck
{
    internal const string ReleasesAddress = "https://api.github.com/repos/inceof/hopfolder/releases?per_page=10";
    internal static Version Installed { get; } = typeof(UpdateCheck).Assembly.GetName().Version!;
    private static readonly TimeSpan Pause = TimeSpan.FromHours(24);

    private sealed record Saved(DateTimeOffset CheckedUtc, string? Latest, string? Announced);

    private readonly string path;
    private readonly Version installed;
    private readonly Func<CancellationToken, Task<string>> fetch;
    private readonly Func<DateTimeOffset> now;
    private Saved saved;
    private bool running;

    internal UpdateCheck(string path, Version installed, Func<CancellationToken, Task<string>>? fetch = null, Func<DateTimeOffset>? now = null)
    {
        this.path = path; this.installed = installed;
        this.fetch = fetch ?? Fetch; this.now = now ?? (() => DateTimeOffset.UtcNow);
        saved = Load(path);
    }

    /// <summary>The newer release found last, also without a connection.</summary>
    internal Version? Available => TryVersion(saved.Latest, out var latest) && latest > installed ? latest : null;
    // A time in the future comes from a wrong clock; it must not stop the checks.
    internal bool Due => !running && (saved.CheckedUtc > now() || now() - saved.CheckedUtc >= Pause);

    /// <summary>A failed request is not remembered, so that the next call tries again.</summary>
    internal async Task Check(CancellationToken token)
    {
        if (!Due) return;
        running = true;
        try
        {
            // Finding the system proxy can block, so nothing of the request runs on the UI thread.
            string text = await Task.Run(() => fetch(token), token);
            Save(saved with { CheckedUtc = now(), Latest = Newest(text)?.ToString(3) });
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException or IOException)
        {
            if (!token.IsCancellationRequested) Diagnostics.WriteError("update-check", "request", e);
        }
        finally { running = false; }
    }

    /// <summary>Whether the newer release still has to be announced; every release is announced once.</summary>
    internal bool Announce()
    {
        if (Available?.ToString(3) is not { } version || saved.Announced == version) return false;
        Save(saved with { Announced = version });
        return true;
    }

    /// <summary>The page is built from the version and never taken from the response.</summary>
    internal static string PageOf(Version version) => "https://github.com/inceof/hopfolder/releases/tag/v" + version.ToString(3);

    /// <summary>Every release so far is marked as a preview, so previews count; a release without files does not.</summary>
    internal static Version? Newest(string releases)
    {
        using var document = JsonDocument.Parse(releases);
        if (document.RootElement.ValueKind != JsonValueKind.Array) throw new JsonException();
        Version? newest = null;
        foreach (var release in document.RootElement.EnumerateArray())
        {
            if (release.ValueKind != JsonValueKind.Object ||
                release.TryGetProperty("draft", out var draft) && draft.ValueKind == JsonValueKind.True ||
                !release.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array || assets.GetArrayLength() == 0 ||
                !release.TryGetProperty("tag_name", out var tag) || tag.ValueKind != JsonValueKind.String) continue;
            if (tag.GetString() is ['v', .. var number] && TryVersion(number, out var version) && (newest is null || version > newest)) newest = version;
        }
        return newest;
    }

    private static bool TryVersion(string? text, out Version version)
    {
        version = new Version();
        if (text is null || !ThreeNumbers().IsMatch(text)) return false;
        version = Version.Parse(text); return true;
    }
    [GeneratedRegex(@"\A[0-9]{1,5}\.[0-9]{1,5}\.[0-9]{1,5}\z")] private static partial Regex ThreeNumbers();

    private static async Task<string> Fetch(CancellationToken token)
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(20), MaxResponseContentBufferSize = 2 * 1024 * 1024 };
        // GitHub refuses requests without a program name.
        client.DefaultRequestHeaders.UserAgent.ParseAdd("HopFolder");
        client.DefaultRequestHeaders.Accept.ParseAdd("application/vnd.github+json");
        return await client.GetStringAsync(ReleasesAddress, token);
    }

    // The file holds only what the next check finds again, so a damaged one is simply replaced.
    private static Saved Load(string path)
    {
        try { return JsonSerializer.Deserialize<Saved>(File.ReadAllBytes(path)) ?? new(default, null, null); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(default, null, null); }
    }
    private void Save(Saved next)
    {
        saved = next;
        try { Directory.CreateDirectory(Path.GetDirectoryName(path)!); File.WriteAllBytes(path, JsonSerializer.SerializeToUtf8Bytes(next)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Diagnostics.WriteError("update-check", "save", e); }
    }
}

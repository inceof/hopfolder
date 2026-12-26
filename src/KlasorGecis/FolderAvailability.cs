using System.Collections.Concurrent;

namespace KlasorGecis;

/// <summary>Busy: an earlier check of another folder in the same lane has still not returned.</summary>
internal enum FolderAvailabilityStatus { Directory, NotDirectory, AccessDenied, Unavailable, TimedOut, Busy }

/// <summary>
/// Checks folders off the UI thread in two bounded lanes, so that a network location
/// that never answers cannot block switching to a folder on a local disk.
/// </summary>
internal sealed class FolderAvailability : IDisposable
{
    private readonly Lane local, other;
    private readonly Func<string, FolderAvailabilityStatus> probe;
    private readonly Func<string, bool> isLocalDisk;
    private int active, maximum;
    internal int MaximumConcurrentChecks => Volatile.Read(ref maximum);

    internal FolderAvailability() : this(ReadDirectory) { }
    internal FolderAvailability(Func<string, FolderAvailabilityStatus> probe, Func<string, bool>? isLocalDisk = null)
    {
        this.probe = probe; this.isLocalDisk = isLocalDisk ?? IsLocalDisk;
        local = new(Probe); other = new(Probe);
    }

    internal async Task<FolderAvailabilityStatus> CheckAsync(string path, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!CoreRules.TryNormalizePath(path, out var normalized)) return FolderAvailabilityStatus.NotDirectory;
        return await (isLocalDisk(normalized) ? local : other).CheckAsync(normalized, token).ConfigureAwait(false);
    }

    internal static string Describe(FolderAvailabilityStatus status) => status switch
    {
        FolderAvailabilityStatus.NotDirectory => Localizer.T("Klasör bulunamadı; geçiş yapılmadı."),
        FolderAvailabilityStatus.AccessDenied => Localizer.T("Bu klasöre erişim izni yok; geçiş yapılmadı."),
        FolderAvailabilityStatus.TimedOut => Localizer.T("Klasör konumu yanıt vermiyor; geçiş yapılmadı."),
        FolderAvailabilityStatus.Busy => Localizer.T("Önceki konum hâlâ yanıt vermiyor; biraz sonra tekrar deneyin."),
        _ => Localizer.T("Bu konum erişilebilir bir klasör değil; geçiş yapılmadı.")
    };

    internal static bool IsDiskVolume(string? device) =>
        device?.StartsWith(@"\Device\HarddiskVolume", StringComparison.OrdinalIgnoreCase) == true;

    // Runs on the UI thread: this reads only the local drive-letter table and never opens
    // the drive. Network, substituted and unknown letters all use the other lane.
    internal static bool IsLocalDisk(string path) => path.Length >= 2 && path[1] == ':' && IsDiskVolume(Native.DosDevice(path[..2]));

    private FolderAvailabilityStatus Probe(string path)
    {
        int count = Interlocked.Increment(ref active);
        for (int seen = maximum; count > seen; seen = maximum) Interlocked.CompareExchange(ref maximum, count, seen);
        try { return probe(path); }
        catch (Exception e) when (e is FileNotFoundException or DirectoryNotFoundException) { return FolderAvailabilityStatus.NotDirectory; }
        catch (UnauthorizedAccessException) { return FolderAvailabilityStatus.AccessDenied; }
        catch (Exception) { return FolderAvailabilityStatus.Unavailable; }
        finally { Interlocked.Decrement(ref active); }
    }

    private static FolderAvailabilityStatus ReadDirectory(string path) =>
        (File.GetAttributes(path) & FileAttributes.Directory) != 0 ? FolderAvailabilityStatus.Directory : FolderAvailabilityStatus.NotDirectory;

    public void Dispose() { local.Dispose(); other.Dispose(); }

    /// <summary>One worker with one request slot, held until the filesystem call returns.</summary>
    private sealed class Lane(Func<string, FolderAvailabilityStatus> probe) : IDisposable
    {
        private sealed record Request(string Path, TaskCompletionSource<FolderAvailabilityStatus> Completion);
        private readonly object gate = new();
        private readonly BlockingCollection<Request> work = new(1);
        private Request? pending;
        private Task<FolderAvailabilityStatus>? observed;
        private Thread? worker;
        private volatile bool disposed;

        internal async Task<FolderAvailabilityStatus> CheckAsync(string path, CancellationToken token)
        {
            Task<FolderAvailabilityStatus>? previous;
            lock (gate) previous = pending is not null && pending.Path != path ? observed : null;
            if (previous is not null) await previous.WaitAsync(token).ConfigureAwait(false);
            Task<FolderAvailabilityStatus> task;
            lock (gate)
            {
                if (disposed) return FolderAvailabilityStatus.Unavailable;
                if (pending is not null && !string.Equals(pending.Path, path, StringComparison.OrdinalIgnoreCase))
                    return FolderAvailabilityStatus.Busy;
                if (pending is null)
                {
                    var request = new Request(path, new(TaskCreationOptions.RunContinuationsAsynchronously));
                    pending = request; observed = Observe(request.Completion.Task);
                    worker ??= StartWorker();
                    work.Add(request);
                }
                task = observed!;
            }
            return await task.WaitAsync(token).ConfigureAwait(false);
        }

        private Thread StartWorker()
        {
            var thread = new Thread(Run) { IsBackground = true, Name = "Folder availability" };
            thread.Start(); return thread;
        }

        private void Run()
        {
            try
            {
                foreach (var request in work.GetConsumingEnumerable())
                {
                    var result = disposed ? FolderAvailabilityStatus.Unavailable : probe(request.Path);
                    lock (gate) { if (ReferenceEquals(pending, request)) { pending = null; observed = null; } }
                    request.Completion.TrySetResult(result);
                }
            }
            finally { work.Dispose(); }
        }

        private static async Task<FolderAvailabilityStatus> Observe(Task<FolderAvailabilityStatus> request)
        {
            try { return await request.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false); }
            catch (TimeoutException) { return FolderAvailabilityStatus.TimedOut; }
        }

        public void Dispose()
        {
            lock (gate)
            {
                if (disposed) return;
                disposed = true; pending?.Completion.TrySetResult(FolderAvailabilityStatus.Unavailable);
                work.CompleteAdding();
                if (worker is null) work.Dispose();
            }
            // A blocked filesystem call remains on its one background worker, never aborted/joined.
        }
    }
}

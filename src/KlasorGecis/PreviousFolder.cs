namespace KlasorGecis;

/// <summary>Remembers where a file dialog was before the last switch. Kept in memory only.</summary>
internal sealed class PreviousFolder
{
    private (WindowIdentity Window, string Path)? _last;

    /// <summary>A location without a file system path cannot be reached again and clears the memory.</summary>
    internal void Remember(DialogTarget target, string? before, string after)
    {
        if (string.Equals(before, after, StringComparison.OrdinalIgnoreCase)) return;
        _last = before is null ? null : (WindowIdentity.ForDialog(target), before);
    }

    internal void Forget(nint window) { if (_last?.Window.Handle == window) _last = null; }

    internal string? For(DialogTarget? target, string? current) => target is not null && _last is { } last && last.Window.Matches(target) &&
        !string.Equals(last.Path, current, StringComparison.OrdinalIgnoreCase) ? last.Path : null;
}

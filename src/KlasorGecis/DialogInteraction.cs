namespace KlasorGecis;

internal enum InteractionRestore { Unavailable, Restored, Skipped }
internal sealed record DialogInteractionSnapshot(nint Edit, string Value,
    int Start, int End, nint OriginalFocus, bool FolderBox);

internal static class DialogInteraction
{
    /// <summary>
    /// Automatic switching needs the person's focus in the dialog's own box. A folder picker
    /// replaces that box's text while it switches, so typed text there keeps the dialog as it is.
    /// </summary>
    internal static bool AllowsAutomatic(DialogTarget target, string? filename) =>
        TryCapture(target, filename) is { } snapshot && !(snapshot.FolderBox && HasTypedText(snapshot.Edit));

    // Windows sets this flag for typing and clears it when a program writes the text.
    internal static bool HasTypedText(nint edit) => Native.SendMessageTimeout(edit, 0xB8, 0, 0, 2, 150, out nint modified) == 0 || modified != 0;

    internal static DialogInteractionSnapshot? TryCapture(DialogTarget target, string? filename)
    {
        nint edit = target.InputEdit;
        bool folderBox = edit != 0 && edit == target.FolderEdit;
        if (edit == 0 || (filename is null && !folderBox) || !target.IsCurrent() ||
            !Native.IsChild(target.Handle, edit) || Native.Class(edit) != "Edit" ||
            !Native.TryReadSelection(edit, out int start, out int end)) return null;
        nint focus = Native.Focus(target.ThreadId);
        // Only the recognized filename or folder Edit is restored. Unknown controls stay untouched.
        return focus == edit ? new(edit, filename ?? "", start, end, focus, folderBox) : null;
    }

    internal static InteractionRestore TryRestore(DialogTarget target, DialogInteractionSnapshot? snapshot,
        nint addressEdit, InputMonitor input, long inputEpoch, uint inputStamp, CancellationToken token)
    {
        if (snapshot is null) return InteractionRestore.Unavailable;
        bool Guard() => !token.IsCancellationRequested && target.IsCurrent() &&
            input.Unchanged(inputEpoch) && input.Received(inputStamp) && Native.IsChild(target.Handle, snapshot.Edit) &&
            snapshot.Edit == target.InputEdit && Native.Class(snapshot.Edit) == "Edit" &&
            Native.IsWindowVisible(snapshot.Edit) && Native.IsWindowEnabled(snapshot.Edit) &&
            // The folder picker itself writes the new folder's name into its box.
            (snapshot.FolderBox || (Native.TryReadText(snapshot.Edit, out string now) && now == snapshot.Value));
        if (!Guard()) return InteractionRestore.Skipped;
        nint focus = Native.Focus(target.ThreadId);
        if (focus == snapshot.Edit)
        {
            if (snapshot.FolderBox) return InteractionRestore.Restored;
            // A changed selection in an already focused filename may belong to the person.
            return Native.TryReadSelection(focus, out int start, out int end) &&
                start == snapshot.Start && end == snapshot.End ? InteractionRestore.Restored : InteractionRestore.Skipped;
        }
        // Do not override another Edit/combo/button selected by the person or another tool.
        if (focus != addressEdit && (focus == 0 || !Native.IsChild(target.Handle, focus) ||
            Native.Class(focus) is "Edit" or "ComboBox" or "Button")) return InteractionRestore.Skipped;
        if (!Guard()) return InteractionRestore.Skipped;
        // One bounded synchronous dialog operation; no queued focus message can wake later.
        // Our code has no other focus-setting operation in flight. Never force foreground.
        if (Native.SendMessageTimeout(target.Handle, 0x28, snapshot.Edit, 1, 0x22, 150, out _) == 0 ||
            Native.Focus(target.ThreadId) != snapshot.Edit || !Guard()) return InteractionRestore.Skipped;
        // The dialog selects the whole folder name on focus; an earlier selection no longer applies.
        if (snapshot.FolderBox) return InteractionRestore.Restored;
        if (Native.SendMessageTimeout(snapshot.Edit, 0xB1, snapshot.Start, snapshot.End, 0x22, 150, out _) == 0)
            return InteractionRestore.Skipped;
        return Guard() && Native.TryReadSelection(snapshot.Edit, out int restoredStart, out int restoredEnd) &&
            restoredStart == snapshot.Start && restoredEnd == snapshot.End ? InteractionRestore.Restored : InteractionRestore.Skipped;
    }
}

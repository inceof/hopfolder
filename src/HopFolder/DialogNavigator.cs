using System.Diagnostics;

namespace HopFolder;

internal sealed record NavigationResult(bool Success, string Code, string Message,
    string? ActualFolder = null, bool? FilenamePreserved = null, bool? FilterPreserved = null,
    InteractionRestore Interaction = InteractionRestore.Unavailable);

internal static class DialogNavigator
{
    internal static async Task<NavigationResult> NavigateAsync(DialogTarget target, string folder, CancellationToken token,
        bool allowPointerMotion = true, uint releaseKey = 0)
    {
        if (token.IsCancellationRequested) return Fail("cancelled", Localizer.T("Geçiş iptal edildi."));
        if (!CoreRules.TryNormalizePath(folder, out var path))
            return Fail("invalid-path", Localizer.T("Bu konum bir dosya sistemi klasörü değil."));
        if (!target.IsCurrent()) return Fail("target-changed", Localizer.T("Dosya penceresi artık etkin değil."));
        if (string.Equals(target.CurrentFolder(), path, StringComparison.OrdinalIgnoreCase))
            return new(true, "already-there", Localizer.T("Zaten bu klasördesiniz."), path);
        string? filename = null;
        if (target.FilenameEdit != 0)
        {
            if (!Native.IsChild(target.Handle, target.FilenameEdit) || !Native.TryReadText(target.FilenameEdit, out filename))
                return Fail("filename-unreadable", Localizer.T("Dosya adı doğrulanamadı; geçiş yapılmadı."));
        }
        int? filter = target.FilterIndex();
        var interaction = DialogInteraction.TryCapture(target, filename);
        string? folderName = null;
        if (interaction is { FolderBox: true }) Native.TryReadText(interaction.Edit, out folderName);
        try
        {
            // Ctrl+G is received on key-down. Wait for the person's modifiers and the shortcut's
            // own key: its later key-up would otherwise be counted as a new interaction.
            if (!await WaitUntil(() => Native.ModifiersReleased() && Native.KeyReleased(releaseKey), target, 1200, token))
                return Fail("modifier-held", Localizer.T("Kısayol tuşlarını bırakıp tekrar deneyin."));
            token.ThrowIfCancellationRequested();
            if (!target.IsCurrent()) return Fail("target-changed", Localizer.T("Dosya penceresi artık etkin değil."));
            using var input = new InputMonitor(allowPointerMotion);
            if (!input.Available) return Fail("input-monitor-unavailable", Localizer.T("Yeni kullanıcı hareketi izlenemedi; geçiş yapılmadı."));
            long inputEpoch = input.Epoch;
            if ((filename is not null && (!Native.TryReadText(target.FilenameEdit, out var currentName) || currentName != filename)) ||
                (filter is not null && target.FilterIndex() != filter) ||
                (interaction is not null && (Native.Focus(target.ThreadId) != interaction.OriginalFocus ||
                    !Native.TryReadSelection(interaction.Edit, out int first, out int last) || first != interaction.Start || last != interaction.End)))
                return Fail("interaction-changed", Localizer.T("Dosya penceresinde yeni bir etkileşim var; geçiş durduruldu."));
            // Ctrl+L targets the address field across localized dialogs. Alt+D can be the
            // Turkish "Dosya adı" mnemonic and must not be used as the address shortcut.
            if (!Native.KeysWithStamp(out uint addressStamp, (0x11, false), (0x4C, false), (0x4C, true), (0x11, true)))
                return FailAccess(target, "input-blocked", Localizer.T("Windows bu pencereye klavye erişimi vermedi."));
            nint edit = 0;
            if (!await WaitUntil(() => target.IsAddressEdit(edit = Native.Focus(target.ThreadId)) && input.Received(addressStamp), target, 650, token))
            {
                return FailAccess(target, "address-unavailable", Localizer.T("Bu pencerenin adres alanına erişilemedi."));
            }
            token.ThrowIfCancellationRequested();
            if (!input.Unchanged(inputEpoch)) return Fail("input-changed", Localizer.T("Yeni bir kullanıcı hareketi algılandı; geçiş durduruldu."));
            if (!target.IsCurrent() || Native.Focus(target.ThreadId) != edit || !target.IsAddressEdit(edit))
                return Fail("focus-changed", Localizer.T("Odak değişti; geçiş durduruldu."));
            if (!Native.SetText(edit, path))
                return FailAccess(target, "address-write-blocked", Localizer.T("Klasör yolu adres alanına yazılamadı."));
            if (!Native.TryReadText(edit, out var addressValue) ||
                !string.Equals(addressValue, path, StringComparison.OrdinalIgnoreCase))
                return Fail("address-mismatch", Localizer.T("Adres alanındaki yol doğrulanamadı."));
            token.ThrowIfCancellationRequested();
            if (!target.IsCurrent() || Native.Focus(target.ThreadId) != edit || !target.IsAddressEdit(edit) ||
                !Native.ModifiersReleased()) return Fail("focus-changed", Localizer.T("Odak değişti; geçiş durduruldu."));
            // Enter is only sent when the address control is provably focused. Never invoke IDOK.
            if (!input.Unchanged(inputEpoch))
                return Fail("input-changed", Localizer.T("Yeni bir kullanıcı hareketi algılandı; geçiş durduruldu."));
            if (!Native.KeysWithStamp(out uint enterStamp, (0x0D, false), (0x0D, true)))
                return Fail("enter-blocked", Localizer.T("Windows klasör geçişine izin vermedi."));
            var (reached, actual) = await ReachedAsync(target, path, () => input.Unchanged(inputEpoch), token);
            if (!reached) return Fail("navigation-unverified", Localizer.T("Klasör geçişi doğrulanamadı. Konumu kontrol edin.")) with { ActualFolder = actual };
            var (filenameSame, filterSame) = await KeptAsync(target, filename, filter, token);
            if (!filenameSame || !filterSame)
                return new(false, "dialog-state-changed", Localizer.T("Dosya adı veya dosya türü değişti; kontrol edin."), actual,
                    filename is null ? null : filenameSame, filter is null ? null : filterSame);
            // A folder picker writes the new name into its box a moment later and would clear the restored selection.
            if (interaction is { FolderBox: true })
                await WaitUntil(() => Native.TryReadText(interaction.Edit, out var name) && name != folderName, target, 300, token, requireForeground: false);
            var restored = DialogInteraction.TryRestore(target, interaction, edit, input, inputEpoch, enterStamp, token);
            // While it finishes, the dialog can take the focus back, have its filename box off or lose the front for a moment.
            var finishing = Stopwatch.StartNew();
            while (restored == InteractionRestore.Skipped && finishing.ElapsedMilliseconds < 500 && !token.IsCancellationRequested &&
                input.Unchanged(inputEpoch) && target.IsRearranging(requireForeground: false) && Native.Focus(target.ThreadId) != interaction!.Edit)
            {
                await Task.Delay(20);
                restored = DialogInteraction.TryRestore(target, interaction, edit, input, inputEpoch, enterStamp, token);
            }
            return new(true, "ok", restored == InteractionRestore.Skipped
                ? Localizer.T("Klasöre geçildi; yeni etkileşime müdahale edilmedi.") : Localizer.T("Klasöre geçildi."),
                actual, filename is null ? null : true, filter is null ? null : true, restored);
        }
        catch (OperationCanceledException)
        {
            return Fail("cancelled", Localizer.T("Geçiş iptal edildi."));
        }
    }

    // These two only look, after the last key was sent. Another window may come to the front for
    // a moment while the dialog opens the folder; that says nothing about the result.
    internal static async Task<(bool Reached, string? Actual)> ReachedAsync(DialogTarget target, string path, Func<bool> untouched,
        CancellationToken token)
    {
        string? actual = null;
        bool there() => string.Equals(actual = target.CurrentFolder(), path, StringComparison.OrdinalIgnoreCase);
        bool reached = await WaitUntil(there, target, 2200, token, requireForeground: false);
        // A slow disk or a busy dialog can need longer. Keep waiting unless the person has gone on.
        if (!reached && untouched())
            reached = await WaitUntil(() => there() || !untouched(), target, 6000, token, requireForeground: false) && there();
        return (reached, actual);
    }

    internal static async Task<(bool Filename, bool Filter)> KeptAsync(DialogTarget target, string? filename, int? filter,
        CancellationToken token)
    {
        // The address changes before the dialog has finished and can answer again. No answer yet is not a changed name.
        string? name = null; int? type = null;
        await WaitUntil(() =>
            (filename is null || (name = Native.TryReadText(target.FilenameEdit, out var now) ? now : null) is not null) &&
            (filter is null || (type = target.FilterIndex()) is not null), target, 5000, token, requireForeground: false);
        return (name == filename, type == filter);
    }

    private static async Task<bool> WaitUntil(Func<bool> condition, DialogTarget target, int limitMs, CancellationToken token, bool requireForeground = true)
    {
        var timer = Stopwatch.StartNew();
        while (timer.ElapsedMilliseconds < limitMs)
        {
            token.ThrowIfCancellationRequested();
            bool current = target.IsCurrent(requireForeground);
            if (!current && !target.IsRearranging(requireForeground)) return false;
            if (current && condition()) return true;
            await Task.Delay(20, token);
        }
        return false;
    }

    private static NavigationResult FailAccess(DialogTarget target, string code, string message)
    {
        if (!StartupSettings.IsAdministrator() &&
            PrivilegePolicy.TryIsElevated(target.ProcessId, out var elevated) && elevated)
            return Fail(code, Localizer.T("Geçiş tamamlanmadı; pencere yönetici yetkisiyle açık olabilir."));
        return Fail(code, message);
    }

    private static NavigationResult Fail(string code, string message) => new(false, code, message);
}

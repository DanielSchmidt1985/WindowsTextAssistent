using ClaudeHotkey.Core.Input;
using ClaudeHotkey.Core.Localization;

namespace ClaudeHotkey.Core.Clipboard;

/// <param name="Text">The selected text, or null when none could be captured.</param>
/// <param name="Message">Message for the user (UI language) when <paramref name="Text"/> is null.</param>
/// <param name="IsRich">The text is Markdown made from formatted source text (lists, headings, bold …); the result is put back as HTML.</param>
public sealed record CaptureResult(string? Text, string? Message, bool IsRich = false)
{
    public bool Success => Text is not null;
}

/// <summary>Seam over the clipboard so <see cref="TextCapture"/> can be tested without the real one.</summary>
public interface IClipboard
{
    uint SequenceNumber { get; }
    string? GetText();
    string? GetHtml();
    void SetText(string text);
    void SetRichText(string plainText, string htmlFragment);
    ClipboardSnapshot Backup();
    void Restore(ClipboardSnapshot snapshot);
    Task<bool> WaitForChangeAsync(uint sequence, TimeSpan timeout);
}

public sealed class SystemClipboard(ClipboardService service) : IClipboard
{
    public uint SequenceNumber => ClipboardService.SequenceNumber;
    public string? GetText() => service.GetText();
    public string? GetHtml() => service.GetHtml();
    public void SetText(string text) => service.SetText(text);
    public void SetRichText(string plainText, string htmlFragment) => service.SetRichText(plainText, htmlFragment);
    public ClipboardSnapshot Backup() => service.Backup();
    public void Restore(ClipboardSnapshot snapshot) => service.Restore(snapshot);
    public Task<bool> WaitForChangeAsync(uint sequence, TimeSpan timeout) => ClipboardService.WaitForChangeAsync(sequence, timeout);
}

/// <summary>Gets the selected text of the foreground window, for both triggers.</summary>
public sealed class TextCapture(IClipboard clipboard, IKeyboardInput keyboard)
{
    public static readonly TimeSpan CopyTimeout = TimeSpan.FromMilliseconds(600);
    private static readonly TimeSpan ModifierTimeout = TimeSpan.FromSeconds(2);
    private const int VirtualKeyC = 0x43;

    public static string NoTextMessage => Lang.T(
        "Kein markierter Text gefunden. Das Programm gibt den Text eventuell nicht per Strg+C heraus.",
        "No selected text found. The program may not hand out its text via Ctrl+C.");
    public static string KeysHeldMessage => Lang.T("Tasten des Hotkeys wurden nicht losgelassen.", "The hotkey keys were not released.");

    /// <summary>
    /// After Ctrl+C+C or Ctrl+X+X: the user copied (cut) on purpose, so the text stays in the
    /// clipboard (as with DeepL). Waits for the app to finish, then reads the text. If the app put
    /// nothing there at all, e.g. Ctrl+X in read-only text (web page, received mail), the clipboard
    /// still holds an old entry; then the tool copies the selection itself like for other hotkeys.
    /// </summary>
    /// <param name="sequenceAtFirstPress">Clipboard sequence number at the first press, before the app reacted.</param>
    /// <param name="sequenceAtSecondPress">The same at the second press.</param>
    /// <param name="hotkeyVirtualKey">C or X; has to be released before the tool sends Ctrl+C.</param>
    public async Task<CaptureResult> AfterUserCopyAsync(uint sequenceAtFirstPress, uint sequenceAtSecondPress, int hotkeyVirtualKey)
    {
        await clipboard.WaitForChangeAsync(sequenceAtSecondPress, CopyTimeout);
        if (clipboard.SequenceNumber == sequenceAtFirstPress)
            return await BySendingCopyAsync(hotkeyVirtualKey);
        // Even without a change at the second press the first one has already put the text there.
        return FromClipboard();
    }

    /// <summary>
    /// After the second hotkey: sends Ctrl+C itself and puts the previous clipboard content back
    /// afterwards, so the user's clipboard is unchanged.
    /// </summary>
    /// <param name="hotkeyVirtualKey">Key of the hotkey; it has to be released before Ctrl+C is sent.</param>
    public async Task<CaptureResult> BySendingCopyAsync(int hotkeyVirtualKey)
    {
        // With Alt still held, Ctrl+C would arrive as Ctrl+Alt+C.
        if (!await keyboard.WaitForModifiersReleasedAsync(ModifierTimeout, hotkeyVirtualKey))
            return new CaptureResult(null, KeysHeldMessage);

        var backup = clipboard.Backup();
        var sequence = clipboard.SequenceNumber;
        keyboard.SendCtrlChord(VirtualKeyC);
        if (!await clipboard.WaitForChangeAsync(sequence, CopyTimeout))
            return new CaptureResult(null, NoTextMessage); // nothing changed, nothing to restore

        try
        {
            return FromClipboard();
        }
        finally
        {
            clipboard.Restore(backup);
        }
    }

    /// <summary>
    /// Formatted text (HTML with lists, headings, emphasis …) becomes Markdown so that Claude can keep
    /// the structure; everything else stays plain text, exactly as before.
    /// </summary>
    private CaptureResult FromClipboard()
    {
        var text = clipboard.GetText();
        if (string.IsNullOrEmpty(text))
            return new CaptureResult(null, NoTextMessage);
        string? markdown = null;
        try
        {
            markdown = RichText.ToMarkdown(clipboard.GetHtml());
        }
        catch (Exception)
        {
            // HTML that cannot be converted is no reason to lose the plain text.
        }
        return markdown is null ? new CaptureResult(text, null) : new CaptureResult(markdown, null, IsRich: true);
    }
}

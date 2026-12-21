using ClaudeHotkey.Core.Clipboard;
using ClaudeHotkey.Core.Claude;
using ClaudeHotkey.Core.Windows;
using static ClaudeHotkey.Tests.TextCaptureTests;

namespace ClaudeHotkey.Tests;

public class RichTextTests
{
    private const string ListHtml =
        "<html><body><!--StartFragment--><h2>Titel</h2><p>Ein <b>fetter</b> Text.</p><ul><li>Eins</li><li>Zwei</li></ul><!--EndFragment--></body></html>";

    [Fact]
    public void Html_with_structure_becomes_markdown()
    {
        var markdown = RichText.ToMarkdown(RichText.ExtractFragment(ListHtml));

        Assert.NotNull(markdown);
        Assert.Contains("## Titel", markdown);
        Assert.Contains("**fetter**", markdown);
        Assert.Contains("- Eins", markdown);
        Assert.Contains("- Zwei", markdown);
    }

    [Fact]
    public void Html_without_structure_stays_plain()
    {
        Assert.Null(RichText.ToMarkdown("<div><span>Hallo</span><br>Welt</div>"));
        Assert.Null(RichText.ToMarkdown(null));
    }

    [Fact]
    public void Markdown_becomes_html_and_plain_text()
    {
        const string markdown = "## Titel\n\nEin **fetter** Text.\n\n- Eins\n- Zwei";

        var html = RichText.ToHtmlFragment(markdown);
        var plain = RichText.ToPlainText(markdown);

        Assert.Contains("<h2>Titel</h2>", html);
        Assert.Contains("<strong>fetter</strong>", html);
        Assert.Contains("<li>Eins</li>", html);
        Assert.Equal("Titel\n\nEin fetter Text.\n\n- Eins\n- Zwei", plain);
    }

    [Fact]
    public void Clipboard_html_has_correct_utf8_offsets()
    {
        var wrapped = RichText.ToClipboardHtml("<p>äö</p>");
        var bytes = System.Text.Encoding.UTF8.GetBytes(wrapped);

        int Offset(string name)
        {
            var start = wrapped.IndexOf(name + ":", StringComparison.Ordinal) + name.Length + 1;
            return int.Parse(wrapped.AsSpan(start, 10));
        }

        Assert.Equal("<p>äö</p>", System.Text.Encoding.UTF8.GetString(bytes, Offset("StartFragment"), Offset("EndFragment") - Offset("StartFragment")));
        Assert.Equal(bytes.Length, Offset("EndHTML"));
        Assert.StartsWith("<html>", System.Text.Encoding.UTF8.GetString(bytes, Offset("StartHTML"), 6));
    }

    [Fact]
    public async Task Capture_of_formatted_text_gives_markdown()
    {
        var clipboard = new FakeClipboard { Text = "alt" };
        var keyboard = new FakeKeyboard(() => { clipboard.SimulateCopy("Titel Eins Zwei"); clipboard.Html = RichText.ExtractFragment(ListHtml); });

        var result = await new TextCapture(clipboard, keyboard).BySendingCopyAsync(0x20);

        Assert.True(result.IsRich);
        Assert.Contains("- Eins", result.Text);
    }

    [Fact]
    public async Task Capture_of_plain_text_stays_unchanged()
    {
        var clipboard = new FakeClipboard { Text = "alt" };
        var keyboard = new FakeKeyboard(() => { clipboard.SimulateCopy("nur Text"); clipboard.Html = "<span>nur Text</span>"; });

        var result = await new TextCapture(clipboard, keyboard).BySendingCopyAsync(0x20);

        Assert.False(result.IsRich);
        Assert.Equal("nur Text", result.Text);
    }

    [Fact]
    public async Task Replace_of_markdown_pastes_html_with_plain_fallback()
    {
        var clipboard = new FakeClipboard { Text = "vorher" };
        var replacer = new TextReplacer(clipboard, new FakeKeyboard(() => { }), new AlwaysForeground(), () => Task.CompletedTask);

        var result = await replacer.ReplaceAsync(new IntPtr(1), "- **Eins**\n- Zwei", TimeSpan.Zero, markdown: true);

        Assert.True(result.Success);
        Assert.Equal("- Eins\n- Zwei", clipboard.RichPlainText);
        Assert.Contains("<strong>Eins</strong>", clipboard.RichHtml);
        Assert.Equal("vorher", clipboard.Text);
    }

    [Fact]
    public void Markdown_request_asks_for_markdown_back()
    {
        var request = new ClaudeRequest("Übersetze", "- a", "haiku", null, TimeSpan.FromSeconds(5), Markdown: true);

        Assert.Contains("Markdown", ClaudeCli.BuildSystemPrompt(request));
        Assert.DoesNotContain("Markdown", ClaudeCli.BuildSystemPrompt(request with { Markdown = false }));
    }

    private sealed class AlwaysForeground : IWindowActivator
    {
        public bool Exists(IntPtr hwnd) => true;
        public bool Activate(IntPtr hwnd) => true;
        public Task<bool> WaitUntilForegroundAsync(IntPtr hwnd, TimeSpan timeout) => Task.FromResult(true);
    }
}

using System.Text;
using System.Text.RegularExpressions;
using Markdig;

namespace ClaudeHotkey.Core.Clipboard;

/// <summary>
/// Keeps the structure of formatted text (lists, headings, bold, italic, tables, links) through a
/// run: the clipboard's HTML becomes Markdown for Claude, Claude's Markdown becomes HTML (plus a
/// plain-text fallback) for the clipboard again. Text without such structure is not touched.
/// </summary>
public static class RichText
{
    private const string StartMarker = "<!--StartFragment-->";
    private const string EndMarker = "<!--EndFragment-->";

    // Only tags that carry structure count. Pure layout (div, span, p, br) does not: apps such as
    // Word or browsers put HTML on the clipboard even for plain text.
    private static readonly Regex StructureTag = new(
        @"<\s*(ul|ol|li|h[1-6]|strong|b|em|i|table|blockquote)\b", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UsePipeTables().Build();

    private static readonly ReverseMarkdown.Converter Converter = new(new ReverseMarkdown.Config
    {
        UnknownTags = ReverseMarkdown.Config.UnknownTagsOption.Bypass,
        GithubFlavored = true,
        RemoveComments = true,
        SmartHrefHandling = true,
    });

    /// <summary>The fragment between the markers of the clipboard format "HTML Format" (or all of it without markers).</summary>
    public static string? ExtractFragment(string? clipboardHtml)
    {
        if (string.IsNullOrWhiteSpace(clipboardHtml))
            return null;
        var start = clipboardHtml.IndexOf(StartMarker, StringComparison.Ordinal);
        var end = clipboardHtml.IndexOf(EndMarker, StringComparison.Ordinal);
        if (start < 0 || end < start)
            return clipboardHtml;
        return clipboardHtml[(start + StartMarker.Length)..end];
    }

    /// <summary>True when the HTML has lists, headings, emphasis, tables or quotes worth keeping.</summary>
    public static bool HasStructure(string? html) => html is not null && StructureTag.IsMatch(html);

    /// <summary>Markdown for the HTML fragment, or null when it has no structure (then the plain text is used).</summary>
    public static string? ToMarkdown(string? htmlFragment)
    {
        if (!HasStructure(htmlFragment))
            return null;
        var markdown = Converter.Convert(htmlFragment!).Replace("\r\n", "\n").Trim();
        return markdown.Length == 0 ? null : markdown;
    }

    public static string ToHtmlFragment(string markdown) => Markdown.ToHtml(markdown, Pipeline).TrimEnd();

    private static readonly Regex Heading = new(@"^#{1,6}[ \t]+", RegexOptions.Multiline | RegexOptions.Compiled);
    private static readonly Regex Bold = new(@"(\*\*|__)(?=\S)(.+?)(?<=\S)\1", RegexOptions.Compiled);
    private static readonly Regex Italic = new(@"(?<![\w*])[*_](?=\S)([^*_\n]+?)(?<=\S)[*_](?![\w*])", RegexOptions.Compiled);
    private static readonly Regex Link = new(@"\[([^\]]+)\]\(([^)\s]+)\)", RegexOptions.Compiled);

    /// <summary>
    /// Plain-text fallback for programs that take no HTML: the Markdown without its emphasis and
    /// heading signs; list markers ("- ", "1. ") and blank lines stay, so the structure stays readable.
    /// </summary>
    public static string ToPlainText(string markdown)
    {
        var text = Heading.Replace(markdown.Replace("\r\n", "\n"), "");
        text = Bold.Replace(text, "$2");
        text = Italic.Replace(text, "$1");
        text = Link.Replace(text, m => m.Groups[1].Value == m.Groups[2].Value ? m.Groups[1].Value : $"{m.Groups[1].Value} ({m.Groups[2].Value})");
        return text.Trim();
    }

    /// <summary>The clipboard format "HTML Format": a header with byte offsets (UTF-8) in front of the HTML.</summary>
    public static string ToClipboardHtml(string htmlFragment)
    {
        const string prefix = "<html><body>\r\n" + StartMarker;
        const string suffix = EndMarker + "\r\n</body></html>";
        const string headerTemplate = "Version:0.9\r\nStartHTML:{0:D10}\r\nEndHTML:{1:D10}\r\nStartFragment:{2:D10}\r\nEndFragment:{3:D10}\r\n";

        var headerLength = string.Format(headerTemplate, 0, 0, 0, 0).Length; // fixed width: offsets are padded
        var startHtml = headerLength;
        var startFragment = startHtml + Encoding.UTF8.GetByteCount(prefix);
        var endFragment = startFragment + Encoding.UTF8.GetByteCount(htmlFragment);
        var endHtml = endFragment + Encoding.UTF8.GetByteCount(suffix);
        return string.Format(headerTemplate, startHtml, endHtml, startFragment, endFragment) + prefix + htmlFragment + suffix;
    }
}

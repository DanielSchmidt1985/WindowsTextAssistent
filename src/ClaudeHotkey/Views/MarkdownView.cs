using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Block = System.Windows.Documents.Block;
using Markdig;
using Markdig.Extensions.Tables;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using MdTable = Markdig.Extensions.Tables.Table;
using MdTableRow = Markdig.Extensions.Tables.TableRow;
using MdTableCell = Markdig.Extensions.Tables.TableCell;
using WpfTable = System.Windows.Documents.Table;

namespace ClaudeHotkey.Views;

/// <summary>
/// Read-only, selectable view of a Markdown text (headings, lists, bold/italic, tables, links, quotes, code).
/// Colours come from the theme tokens by resource reference, so a theme switch is followed.
/// </summary>
public sealed class MarkdownView : FlowDocumentScrollViewer
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().UsePipeTables().Build();

    public static readonly DependencyProperty MarkdownProperty = DependencyProperty.Register(
        nameof(Markdown), typeof(string), typeof(MarkdownView),
        new PropertyMetadata("", (d, e) => ((MarkdownView)d).Render((string?)e.NewValue ?? "")));

    public string Markdown
    {
        get => (string)GetValue(MarkdownProperty);
        set => SetValue(MarkdownProperty, value);
    }

    public MarkdownView()
    {
        IsToolBarVisible = false;
        IsSelectionEnabled = true;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
        MinZoom = MaxZoom = Zoom = 100; // Ctrl+wheel belongs to the window's UI scale
        Focusable = true;
    }

    private void Render(string markdown)
    {
        var document = new FlowDocument { PagePadding = new Thickness(4), TextAlignment = TextAlignment.Left };
        document.SetResourceReference(TextElement.FontFamilyProperty, "UiFont");
        document.SetResourceReference(TextElement.FontSizeProperty, "FontSize");
        document.SetResourceReference(TextElement.ForegroundProperty, "TextBrush");
        foreach (var block in BuildBlocks(Markdig.Markdown.Parse(markdown.Replace("\r\n", "\n"), Pipeline), 0))
            document.Blocks.Add(block);
        Document = document;
    }

    /// <summary>The blocks of a container as WPF blocks; <paramref name="depth"/> tells nested lists from top-level ones.</summary>
    internal static IEnumerable<Block> BuildBlocks(IEnumerable<MarkdownObject> blocks, int depth)
    {
        foreach (var block in blocks)
        {
            switch (block)
            {
                case HeadingBlock heading:
                {
                    var p = new Paragraph { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, depth == 0 ? 6 : 2, 0, 4) };
                    p.FontSize = heading.Level switch { 1 => 20, 2 => 17, 3 => 15, _ => 13 };
                    AddInlines(p.Inlines, heading.Inline);
                    yield return p;
                    break;
                }
                case ParagraphBlock paragraph:
                {
                    var p = new Paragraph { Margin = new Thickness(0, 0, 0, depth == 0 ? 8 : 2) };
                    AddInlines(p.Inlines, paragraph.Inline);
                    yield return p;
                    break;
                }
                case ListBlock list:
                    yield return BuildList(list, depth);
                    break;
                case QuoteBlock quote:
                {
                    var section = new Section { Margin = new Thickness(0, 0, 0, 8), Padding = new Thickness(10, 0, 0, 0), BorderThickness = new Thickness(3, 0, 0, 0) };
                    section.SetResourceReference(Block.BorderBrushProperty, "BorderBrush");
                    section.SetResourceReference(TextElement.ForegroundProperty, "MutedTextBrush");
                    foreach (var inner in BuildBlocks(quote, depth + 1))
                        section.Blocks.Add(inner);
                    yield return section;
                    break;
                }
                case CodeBlock code:
                {
                    var text = string.Join("\n", code.Lines.Lines.Take(code.Lines.Count).Select(l => l.ToString()));
                    var p = new Paragraph(new Run(text)) { FontFamily = new FontFamily("Consolas"), Padding = new Thickness(6), Margin = new Thickness(0, 0, 0, 8) };
                    p.SetResourceReference(Block.BackgroundProperty, "SurfaceBrush");
                    yield return p;
                    break;
                }
                case MdTable table:
                    yield return BuildTable(table);
                    break;
                case ThematicBreakBlock:
                {
                    var line = new Border { Height = 1, Margin = new Thickness(0, 4, 0, 8) };
                    line.SetResourceReference(Border.BackgroundProperty, "BorderBrush");
                    yield return new BlockUIContainer(line);
                    break;
                }
                case LeafBlock leaf: // HTML blocks and anything else: show its text
                {
                    var text = leaf.Lines.ToString();
                    if (text.Length > 0)
                        yield return new Paragraph(new Run(text)) { Margin = new Thickness(0, 0, 0, 8) };
                    break;
                }
                case ContainerBlock container:
                    foreach (var inner in BuildBlocks(container, depth))
                        yield return inner;
                    break;
            }
        }
    }

    private static List BuildList(ListBlock list, int depth)
    {
        var result = new List
        {
            MarkerStyle = list.IsOrdered ? TextMarkerStyle.Decimal : depth == 0 ? TextMarkerStyle.Disc : TextMarkerStyle.Circle,
            Margin = new Thickness(0, 0, 0, depth == 0 ? 8 : 2),
            Padding = new Thickness(22, 0, 0, 0),
        };
        if (list.IsOrdered && int.TryParse(list.OrderedStart, out var start))
            result.StartIndex = start;
        foreach (var item in list.OfType<ListItemBlock>())
        {
            var listItem = new ListItem();
            foreach (var block in BuildBlocks(item, depth + 1))
                listItem.Blocks.Add(block);
            result.ListItems.Add(listItem);
        }
        return result;
    }

    private static WpfTable BuildTable(MdTable table)
    {
        var result = new WpfTable { CellSpacing = 0, Margin = new Thickness(0, 0, 0, 8) };
        var columns = table.OfType<MdTableRow>().Select(r => r.Count).DefaultIfEmpty(0).Max();
        for (var i = 0; i < columns; i++)
            result.Columns.Add(new TableColumn());
        var group = new TableRowGroup();
        foreach (var row in table.OfType<MdTableRow>())
        {
            var tableRow = new System.Windows.Documents.TableRow();
            foreach (var cell in row.OfType<MdTableCell>())
            {
                var wpfCell = new System.Windows.Documents.TableCell { Padding = new Thickness(6, 3, 6, 3), BorderThickness = new Thickness(0, 0, 0, 1) };
                wpfCell.SetResourceReference(Block.BorderBrushProperty, "BorderBrush");
                if (row.IsHeader)
                    wpfCell.FontWeight = FontWeights.SemiBold;
                foreach (var block in BuildBlocks(cell, 1))
                {
                    if (block is Paragraph p)
                        p.Margin = new Thickness(0);
                    wpfCell.Blocks.Add(block);
                }
                tableRow.Cells.Add(wpfCell);
            }
            group.Rows.Add(tableRow);
        }
        result.RowGroups.Add(group);
        return result;
    }

    private static void AddInlines(InlineCollection target, ContainerInline? container)
    {
        if (container is null)
            return;
        for (var inline = container.FirstChild; inline is not null; inline = inline.NextSibling)
        {
            switch (inline)
            {
                case LiteralInline literal:
                    target.Add(new Run(literal.Content.ToString()));
                    break;
                case LineBreakInline lineBreak:
                    if (lineBreak.IsHard) target.Add(new LineBreak()); else target.Add(new Run(" "));
                    break;
                case CodeInline code:
                {
                    var run = new Run(code.Content) { FontFamily = new FontFamily("Consolas") };
                    run.SetResourceReference(TextElement.BackgroundProperty, "SurfaceBrush");
                    target.Add(run);
                    break;
                }
                case EmphasisInline emphasis:
                {
                    Span span = emphasis.DelimiterCount >= 2 ? new Bold() : new Italic();
                    var content = span.Inlines;
                    if (emphasis.DelimiterCount >= 3)
                    {
                        var italic = new Italic();
                        span.Inlines.Add(italic);
                        content = italic.Inlines;
                    }
                    AddInlines(content, emphasis);
                    target.Add(span);
                    break;
                }
                case LinkInline { IsImage: true } image:
                    AddInlines(target, image); // the alt text
                    break;
                case LinkInline link:
                {
                    var hyperlink = new Hyperlink();
                    hyperlink.SetResourceReference(TextElement.ForegroundProperty, "AccentBrush");
                    if (Uri.TryCreate(link.Url, UriKind.Absolute, out var uri))
                    {
                        hyperlink.NavigateUri = uri;
                        hyperlink.ToolTip = uri.ToString();
                        hyperlink.RequestNavigate += (_, e) => Open(e.Uri);
                    }
                    AddInlines(hyperlink.Inlines, link);
                    if (hyperlink.Inlines.Count == 0)
                        hyperlink.Inlines.Add(new Run(link.Url ?? ""));
                    target.Add(hyperlink);
                    break;
                }
                case AutolinkInline auto:
                    target.Add(new Run(auto.Url));
                    break;
                case HtmlInline html:
                    if (html.Tag.StartsWith("<br", StringComparison.OrdinalIgnoreCase))
                        target.Add(new LineBreak());
                    break;
                case ContainerInline nested:
                    AddInlines(target, nested);
                    break;
            }
        }
    }

    /// <summary>Only web and mail links; anything else (file:, javascript:, …) is not opened from model output.</summary>
    private static void Open(Uri uri)
    {
        if (uri.Scheme is not ("http" or "https" or "mailto"))
            return;
        try { Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception) { /* no handler for the link: nothing to do */ }
    }
}

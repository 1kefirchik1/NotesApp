using System.Globalization;
using System.Net;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace NotesApp.Ui.Editor;

/// <summary>Записывает документ WPF обратно в тот же небольшой набор HTML-тегов и выделяет из него простой текст.</summary>
public static class HtmlDocumentWriter
{
    public static string ToHtml(FlowDocument document)
    {
        var builder = new StringBuilder();
        WriteBlocks(builder, document.Blocks);
        return builder.ToString();
    }

    public static string ToText(FlowDocument document)
    {
        var lines = new List<string>();
        TextBlocks(lines, document.Blocks, "");
        return string.Join("\n", lines);
    }

    // ---------- HTML ----------

    private static void WriteBlocks(StringBuilder html, IEnumerable<Block> blocks)
    {
        foreach (var block in blocks)
        {
            switch (block)
            {
                case Paragraph paragraph:
                    var tag = paragraph.Tag as string is "h1" or "h2" or "h3" ? (string)paragraph.Tag : "p";
                    html.Append('<').Append(tag).Append('>');
                    var before = html.Length;
                    WriteInlines(html, paragraph.Inlines);
                    if (html.Length == before) html.Append("<br>");
                    html.Append("</").Append(tag).Append('>');
                    break;
                case List list:
                    WriteList(html, list);
                    break;
                case Section section:
                    WriteBlocks(html, section.Blocks);
                    break;
            }
        }
    }

    private static void WriteList(StringBuilder html, List list)
    {
        var checklist = list.Tag as string == DocumentStyles.ChecklistTag;
        var tag = !checklist && list.MarkerStyle is TextMarkerStyle.Decimal or TextMarkerStyle.LowerLatin
            or TextMarkerStyle.UpperLatin or TextMarkerStyle.LowerRoman or TextMarkerStyle.UpperRoman
            ? "ol"
            : "ul";
        html.Append('<').Append(tag).Append(checklist ? " class=\"checklist\"" : "").Append('>');
        foreach (var item in list.ListItems)
        {
            html.Append("<li");
            if (checklist)
            {
                var box = item.Blocks.FirstBlock is Paragraph { Inlines.FirstInline: InlineUIContainer { Child: CheckBox cb } }
                    ? cb
                    : null;
                html.Append(box?.IsChecked == true ? " data-checked=\"true\"" : " data-checked=\"false\"");
            }

            html.Append('>');
            foreach (var block in item.Blocks)
            {
                if (block is Paragraph paragraph)
                {
                    WriteInlines(html, paragraph.Inlines);
                    // Несколько абзацев в одном пункте разделяем переносом строки.
                    if (paragraph.NextBlock is Paragraph) html.Append("<br>");
                }
                else WriteBlocks(html, [block]);
            }

            html.Append("</li>");
        }

        html.Append("</").Append(tag).Append('>');
    }

    private static void WriteInlines(StringBuilder html, IEnumerable<Inline> inlines)
    {
        foreach (var inline in inlines)
        {
            switch (inline)
            {
                case Run run:
                    WriteRun(html, run);
                    break;
                case LineBreak:
                    html.Append("<br>");
                    break;
                case Hyperlink link:
                    if (link.NavigateUri is { IsAbsoluteUri: true } uri && uri.Scheme is "http" or "https" or "mailto")
                    {
                        html.Append("<a href=\"").Append(WebUtility.HtmlEncode(uri.OriginalString)).Append("\">");
                        WriteInlines(html, link.Inlines);
                        html.Append("</a>");
                    }
                    else WriteInlines(html, link.Inlines);
                    break;
                case Span span:
                    WriteInlines(html, span.Inlines);
                    break;
                case InlineUIContainer { Child: Image image }:
                    if (DocumentStyles.ImageName(image) is { } name)
                    {
                        html.Append("<img src=\"").Append(DocumentStyles.ImageUrl(name)).Append('"');
                        if (!double.IsNaN(image.Width) && image.Width >= 1)
                            html.Append(" width=\"")
                                .Append(((int)Math.Round(image.Width)).ToString(CultureInfo.InvariantCulture))
                                .Append('"');
                        html.Append('>');
                    }

                    break;
                // Флажок списка задач записывается через data-checked у пункта.
            }
        }
    }

    private sealed record Look(bool Bold, bool Italic, bool Underline, bool Strike, string? Color);

    private static void WriteRun(StringBuilder html, Run run)
    {
        var text = run.Text;
        if (text.Length == 0) return;
        var look = LookOf(run);

        if (look.Color is not null) html.Append("<font color=\"").Append(look.Color).Append("\">");
        if (look.Bold) html.Append("<b>");
        if (look.Italic) html.Append("<i>");
        if (look.Underline) html.Append("<u>");
        if (look.Strike) html.Append("<s>");
        html.Append(Escape(text));
        if (look.Strike) html.Append("</s>");
        if (look.Underline) html.Append("</u>");
        if (look.Italic) html.Append("</i>");
        if (look.Bold) html.Append("</b>");
        if (look.Color is not null) html.Append("</font>");
    }

    /// <summary>Оформление берётся с самого фрагмента и с его родителей до абзаца, ближайшее значение главнее.</summary>
    private static Look LookOf(Run run)
    {
        bool? bold = null, italic = null, underline = null, strike = null;
        string? color = null;
        for (TextElement? element = run; element is not null and not Block; element = element.Parent as TextElement)
        {
            if (bold is null && Local(element, TextElement.FontWeightProperty) is FontWeight w) bold = w >= FontWeights.SemiBold;
            if (italic is null && Local(element, TextElement.FontStyleProperty) is FontStyle s) italic = s == FontStyles.Italic || s == FontStyles.Oblique;
            if (color is null && Local(element, TextElement.ForegroundProperty) is SolidColorBrush brush &&
                !ReferenceEquals(brush, DocumentStyles.LinkBrush))
                color = $"#{brush.Color.R:X2}{brush.Color.G:X2}{brush.Color.B:X2}";
            if (underline is null && strike is null && element is Inline inline &&
                Local(element, Inline.TextDecorationsProperty) is TextDecorationCollection decorations)
            {
                underline = decorations.Any(d => d.Location == TextDecorationLocation.Underline);
                strike = decorations.Any(d => d.Location == TextDecorationLocation.Strikethrough);
            }

            if (element is Bold) bold ??= true;
            if (element is Italic) italic ??= true;
            if (element is Underline) underline ??= true;
        }

        return new Look(bold == true, italic == true, underline == true, strike == true, color);
    }

    private static object? Local(DependencyObject element, DependencyProperty property)
    {
        var value = element.ReadLocalValue(property);
        return value == DependencyProperty.UnsetValue ? null : value;
    }

    private static string Escape(string text)
    {
        var builder = new StringBuilder(text.Length + 8);
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            switch (c)
            {
                case '&': builder.Append("&amp;"); break;
                case '<': builder.Append("&lt;"); break;
                case '>': builder.Append("&gt;"); break;
                case '\u00A0': builder.Append("&nbsp;"); break;
                case '\r': break;
                case '\n': builder.Append("<br>"); break;
                // Пробелы подряд и в начале без &nbsp; браузерная вёрстка схлопнула бы.
                case ' ' when i == 0 || text[i - 1] == ' ': builder.Append("&nbsp;"); break;
                default: builder.Append(c); break;
            }
        }

        return builder.ToString();
    }

    // ---------- простой текст ----------

    private static void TextBlocks(List<string> lines, IEnumerable<Block> blocks, string prefix)
    {
        foreach (var block in blocks)
        {
            switch (block)
            {
                case Paragraph paragraph:
                    lines.Add(prefix + ParagraphText(paragraph));
                    break;
                case List list:
                    var number = list.StartIndex;
                    var checklist = list.Tag as string == DocumentStyles.ChecklistTag;
                    foreach (var item in list.ListItems)
                    {
                        string marker;
                        if (checklist)
                        {
                            var box = item.Blocks.FirstBlock is Paragraph { Inlines.FirstInline: InlineUIContainer { Child: CheckBox cb } }
                                ? cb
                                : null;
                            marker = box?.IsChecked == true ? "[x] " : "[ ] ";
                        }
                        else if (list.MarkerStyle is TextMarkerStyle.Decimal) marker = number++ + ". ";
                        else marker = "• ";
                        var inner = new List<string>();
                        TextBlocks(inner, item.Blocks, "");
                        for (var i = 0; i < inner.Count; i++)
                            lines.Add(prefix + (i == 0 ? marker : new string(' ', marker.Length)) + inner[i]);
                    }

                    break;
                case Section section:
                    TextBlocks(lines, section.Blocks, prefix);
                    break;
            }
        }
    }

    private static string ParagraphText(Paragraph paragraph)
    {
        var builder = new StringBuilder();
        AppendText(builder, paragraph.Inlines);
        return builder.ToString();
    }

    private static void AppendText(StringBuilder builder, IEnumerable<Inline> inlines)
    {
        foreach (var inline in inlines)
        {
            switch (inline)
            {
                case Run run: builder.Append(run.Text); break;
                case LineBreak: builder.Append('\n'); break;
                case Span span: AppendText(builder, span.Inlines); break;
            }
        }
    }
}

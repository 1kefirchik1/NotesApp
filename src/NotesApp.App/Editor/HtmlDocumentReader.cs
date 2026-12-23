using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using NotesApp.Core.Services;

namespace NotesApp.Ui.Editor;

/// <summary>
/// Превращает сохранённый HTML заметки (небольшой набор тегов) в документ WPF.
/// Всё неизвестное отбрасывается, поэтому чужая разметка и скрипты внутрь редактора не попадают.
/// </summary>
public sealed partial class HtmlDocumentReader(string imagesFolder)
{
    private static readonly HashSet<string> Void = ["br", "img", "hr", "meta", "link", "input"];
    private static readonly HashSet<string> Dropped = ["script", "style", "head", "title", "template", "svg",
        "math", "noscript", "iframe", "object", "embed"];
    private static readonly HashSet<string> BlockTags = ["p", "div", "h1", "h2", "h3", "h4", "h5", "h6",
        "blockquote", "pre", "li", "ul", "ol", "table", "tr", "section", "article"];

    [GeneratedRegex(@"<!--.*?-->|<(/?)([A-Za-z][A-Za-z0-9]*)((?:""[^""]*""|'[^']*'|[^>""'])*)>", RegexOptions.Singleline)]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"([A-Za-z_:][-A-Za-z0-9_:.]*)(?:\s*=\s*(?:""([^""]*)""|'([^']*)'|([^\s""'>]+)))?")]
    private static partial Regex AttributeRegex();

    private sealed record Format(bool Bold, bool Italic, bool Underline, bool Strike, Brush? Color);

    private sealed class Frame(string tag, Format format, BlockCollection blocks, Hyperlink? link, string? blockTag)
    {
        public string Tag { get; } = tag;
        public Format Format { get; } = format;
        public BlockCollection Blocks { get; } = blocks;
        public Hyperlink? Link { get; } = link;
        public string? BlockTag { get; } = blockTag;
    }

    private FlowDocument _document = new();
    private BlockCollection _blocks = null!;
    private Paragraph? _paragraph;
    private Format _format = new(false, false, false, false, null);
    private Hyperlink? _link;
    private string? _blockTag;
    private bool _pre;
    private readonly Stack<Frame> _stack = new();

    public FlowDocument Read(string html)
    {
        _document = new FlowDocument { PagePadding = new Thickness(12, 8, 12, 8) };
        _blocks = _document.Blocks;
        _paragraph = null;
        _format = new Format(false, false, false, false, null);
        _link = null;
        _blockTag = null;
        _pre = false;
        _stack.Clear();

        var position = 0;
        foreach (Match match in TagRegex().Matches(html ?? ""))
        {
            if (match.Index > position) Text(html![position..match.Index]);
            position = match.Index + match.Length;
            if (match.Groups[2].Length == 0) continue; // комментарий
            var tag = match.Groups[2].Value.ToLowerInvariant();
            if (match.Groups[1].Length > 0) Close(tag);
            else Open(tag, match.Groups[3].Value, match.Value.EndsWith("/>"));
        }

        if (html is not null && position < html.Length) Text(html[position..]);
        while (_stack.Count > 0) Pop();
        Flush();

        if (_document.Blocks.Count == 0) _document.Blocks.Add(DocumentStyles.NewParagraph());
        foreach (var list in DocumentStyles.AllLists(_document.Blocks))
            if (list.Tag as string == DocumentStyles.ChecklistTag) DocumentStyles.EnsureCheckBoxes(list);
        return _document;
    }

    private void Open(string tag, string attributeText, bool selfClosed)
    {
        if (_skipUntil is not null) return;
        var attributes = ParseAttributes(attributeText);

        // Содержимое «опасных» элементов пропускаем целиком, вместе со вложенными тегами.
        if (Dropped.Contains(tag))
        {
            if (!selfClosed) _skipUntil = tag;
            return;
        }

        switch (tag)
        {
            case "br":
                AddInline(new LineBreak());
                return;
            case "img":
                AddImage(attributes);
                return;
        }

        if (Void.Contains(tag)) return;

        var previous = new Frame(tag, _format, _blocks, _link, _blockTag);
        var isBlock = BlockTags.Contains(tag);
        if (isBlock) Flush();

        switch (tag)
        {
            case "b" or "strong": _format = _format with { Bold = true }; break;
            case "i" or "em": _format = _format with { Italic = true }; break;
            case "u": _format = _format with { Underline = true }; break;
            case "s" or "strike" or "del": _format = _format with { Strike = true }; break;
            case "code": break;
            case "h1": _blockTag = "h1"; break;
            case "h2": _blockTag = "h2"; break;
            case "h3" or "h4" or "h5" or "h6": _blockTag = "h3"; break;
            case "pre": _pre = true; break;
            case "font":
                if (attributes.TryGetValue("color", out var fontColor)) _format = _format with { Color = ParseColor(fontColor) ?? _format.Color };
                break;
            case "a":
                if (attributes.TryGetValue("href", out var href) && IsSafeLink(href, out var uri))
                {
                    var link = new Hyperlink { NavigateUri = uri, Foreground = DocumentStyles.LinkBrush, ToolTip = href };
                    AddInline(link);
                    _link = link;
                }
                break;
            case "ul" or "ol":
            {
                var list = new List { Margin = new Thickness(0, 0, 0, 6) };
                if (tag == "ol") list.MarkerStyle = TextMarkerStyle.Decimal;
                else if (attributes.TryGetValue("class", out var cls) &&
                         cls.Split(' ').Contains(DocumentStyles.ChecklistTag))
                    DocumentStyles.MakeChecklist(list);
                else list.MarkerStyle = TextMarkerStyle.Disc;
                _blocks.Add(list);
                _lists.Push(list);
                break;
            }
            case "li" when _lists.Count > 0:
            {
                var list = _lists.Peek();
                var item = new ListItem();
                list.ListItems.Add(item);
                _blocks = item.Blocks;
                if (list.Tag as string == DocumentStyles.ChecklistTag)
                {
                    var paragraph = NewParagraph();
                    paragraph.Inlines.Add(DocumentStyles.NewCheckBox(
                        attributes.TryGetValue("data-checked", out var value) && value == "true"));
                    _paragraph = paragraph;
                    item.Blocks.Add(paragraph);
                }

                break;
            }
        }

        // Стиль в атрибуте style: цвет, жирность, курсив, зачёркивание и подчёркивание.
        if (attributes.TryGetValue("style", out var style)) ApplyStyle(style);

        if (!selfClosed) _stack.Push(previous);
    }

    private string? _skipUntil;
    private readonly Stack<List> _lists = new();

    private void Close(string tag)
    {
        if (_skipUntil is not null)
        {
            if (_skipUntil == tag) _skipUntil = null;
            return;
        }

        if (!_stack.Any(f => f.Tag == tag)) return; // лишний закрывающий тег
        while (_stack.Count > 0)
        {
            var closed = _stack.Peek().Tag;
            Pop();
            if (closed == tag) break;
        }
    }

    private void Pop()
    {
        var frame = _stack.Pop();
        if (BlockTags.Contains(frame.Tag)) Flush();
        if (frame.Tag is "ul" or "ol" && _lists.Count > 0) _lists.Pop();
        _format = frame.Format;
        _blocks = frame.Blocks;
        _link = frame.Link;
        _blockTag = frame.BlockTag;
        if (frame.Tag == "pre") _pre = false;
    }

    private void Text(string raw)
    {
        if (_skipUntil is not null) return;
        var text = WebUtility.HtmlDecode(raw);
        if (!_pre)
        {
            // Как в браузере: переносы и повторяющиеся пробелы между словами сжимаются в один.
            text = Regex.Replace(text, @"[ \t\r\n\f]+", " ");
            if (_paragraph is null || _paragraph.Inlines.Count == 0 || EndsWithBreak(_paragraph) ||
                (_paragraph.Inlines.Count == 1 && DocumentStyles.IsCheckBox(_paragraph.Inlines.FirstInline)))
                text = text.TrimStart(' ');
            if (text.Length == 0) return;
        }
        else
        {
            text = text.Replace("\r\n", "\n");
            var lines = text.Split('\n');
            for (var i = 0; i < lines.Length; i++)
            {
                if (i > 0) AddInline(new LineBreak());
                if (lines[i].Length > 0) AddRun(lines[i]);
            }

            return;
        }

        AddRun(text);
    }

    private static bool EndsWithBreak(Paragraph paragraph) => paragraph.Inlines.LastInline is LineBreak;

    private void AddRun(string text)
    {
        var run = new Run(text);
        if (_format.Bold) run.FontWeight = FontWeights.Bold;
        if (_format.Italic) run.FontStyle = FontStyles.Italic;
        if (_format.Underline || _format.Strike)
        {
            var decorations = new TextDecorationCollection();
            if (_format.Underline) decorations.Add(new TextDecoration { Location = TextDecorationLocation.Underline });
            if (_format.Strike) decorations.Add(new TextDecoration { Location = TextDecorationLocation.Strikethrough });
            run.TextDecorations = decorations;
        }

        if (_format.Color is not null) run.Foreground = _format.Color;
        AddInline(run);
    }

    private void AddImage(Dictionary<string, string> attributes)
    {
        if (!attributes.TryGetValue("src", out var src) || !src.StartsWith(ImageService.UrlPrefix, StringComparison.Ordinal))
            return;
        var name = src[ImageService.UrlPrefix.Length..];
        if (!Regex.IsMatch(name, @"^[A-Za-z0-9]+\.(png|jpg|gif|webp|bmp)$")) return;

        double? width = null;
        if (attributes.TryGetValue("width", out var w) &&
            int.TryParse(w, NumberStyles.None, CultureInfo.InvariantCulture, out var value) && value is > 0 and < 10000)
            width = value;
        AddInline(new InlineUIContainer(DocumentStyles.NewImage(imagesFolder, name, width)));
    }

    private void AddInline(Inline inline)
    {
        if (_link is not null && inline != _link) _link.Inlines.Add(inline);
        else CurrentParagraph().Inlines.Add(inline);
    }

    private Paragraph NewParagraph() => DocumentStyles.NewParagraph(_blockTag);

    private Paragraph CurrentParagraph()
    {
        if (_paragraph is not null) return _paragraph;
        _paragraph = NewParagraph();
        _blocks.Add(_paragraph);
        return _paragraph;
    }

    private void Flush()
    {
        if (_paragraph is null) return;
        // Завершающий перенос строки в конце абзаца в HTML ничего не значит.
        if (_paragraph.Inlines.LastInline is LineBreak last) _paragraph.Inlines.Remove(last);
        _paragraph = null;
    }

    private void ApplyStyle(string style)
    {
        foreach (var part in style.Split(';'))
        {
            var pair = part.Split(':', 2);
            if (pair.Length != 2) continue;
            var name = pair[0].Trim().ToLowerInvariant();
            var value = pair[1].Trim().ToLowerInvariant();
            switch (name)
            {
                case "color":
                    _format = _format with { Color = ParseColor(value) ?? _format.Color };
                    break;
                case "font-weight":
                    if (value is "bold" or "bolder" || int.TryParse(value, out var weight) && weight >= 600)
                        _format = _format with { Bold = true };
                    break;
                case "font-style":
                    if (value is "italic" or "oblique") _format = _format with { Italic = true };
                    break;
                case "text-decoration" or "text-decoration-line":
                    if (value.Contains("underline")) _format = _format with { Underline = true };
                    if (value.Contains("line-through")) _format = _format with { Strike = true };
                    break;
            }
        }
    }

    private static Dictionary<string, string> ParseAttributes(string text)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in AttributeRegex().Matches(text))
        {
            var value = match.Groups[2].Success ? match.Groups[2].Value
                : match.Groups[3].Success ? match.Groups[3].Value
                : match.Groups[4].Value;
            result[match.Groups[1].Value.ToLowerInvariant()] = WebUtility.HtmlDecode(value);
        }

        return result;
    }

    private static bool IsSafeLink(string href, out Uri? uri)
    {
        uri = null;
        return Uri.TryCreate(href, UriKind.Absolute, out uri) &&
               uri.Scheme is "http" or "https" or "mailto";
    }

    internal static Brush? ParseColor(string value)
    {
        value = value.Trim();
        try
        {
            var match = Regex.Match(value, @"^rgba?\(\s*(\d+)[\s,]+(\d+)[\s,]+(\d+)");
            Color color;
            if (match.Success)
                color = Color.FromRgb(Channel(match.Groups[1].Value), Channel(match.Groups[2].Value),
                    Channel(match.Groups[3].Value));
            else if (Regex.IsMatch(value, @"^#([0-9A-Fa-f]{3}|[0-9A-Fa-f]{6})$") ||
                     Regex.IsMatch(value, @"^[A-Za-z]{3,20}$"))
                color = (Color)ColorConverter.ConvertFromString(value);
            else return null;
            var brush = new SolidColorBrush(Color.FromRgb(color.R, color.G, color.B));
            brush.Freeze();
            return brush;
        }
        catch (Exception ex) when (ex is FormatException or NotSupportedException or OverflowException)
        {
            return null;
        }
    }

    private static byte Channel(string text) => (byte)Math.Clamp(int.Parse(text, CultureInfo.InvariantCulture), 0, 255);
}

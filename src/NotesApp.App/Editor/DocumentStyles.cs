using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NotesApp.Core.Services;

namespace NotesApp.Ui.Editor;

/// <summary>Общие для чтения, записи и самого редактора правила оформления документа.</summary>
public static class DocumentStyles
{
    public const string ChecklistTag = "checklist";
    public const double DefaultImageWidth = 480;
    public static readonly Brush LinkBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x3B, 0x82, 0xF6)));

    public static Paragraph NewParagraph(string? blockTag = null)
    {
        var paragraph = new Paragraph { Margin = new Thickness(0, 0, 0, 6) };
        ApplyBlockTag(paragraph, blockTag);
        return paragraph;
    }

    /// <summary>Заголовок задаётся на абзаце, а не на тексте: так «Обычный текст» просто снимает его.</summary>
    public static void ApplyBlockTag(Paragraph paragraph, string? tag)
    {
        switch (tag)
        {
            case "h1":
                paragraph.Tag = "h1";
                paragraph.FontSize = 28;
                paragraph.FontWeight = FontWeights.Bold;
                break;
            case "h2":
                paragraph.Tag = "h2";
                paragraph.FontSize = 22;
                paragraph.FontWeight = FontWeights.Bold;
                break;
            case "h3":
                paragraph.Tag = "h3";
                paragraph.FontSize = 18;
                paragraph.FontWeight = FontWeights.Bold;
                break;
            default:
                paragraph.Tag = null;
                paragraph.ClearValue(TextElement.FontSizeProperty);
                paragraph.ClearValue(TextElement.FontWeightProperty);
                break;
        }
    }

    public static InlineUIContainer NewCheckBox(bool isChecked) => new(new CheckBox
    {
        IsChecked = isChecked,
        VerticalAlignment = VerticalAlignment.Center,
        Margin = new Thickness(0, 0, 8, 0),
        Cursor = System.Windows.Input.Cursors.Arrow
    })
    { BaselineAlignment = BaselineAlignment.Center };

    public static bool IsCheckBox(Inline? inline) => inline is InlineUIContainer { Child: CheckBox };

    /// <summary>Делает из списка список задач: у каждого пункта в начале стоит флажок.</summary>
    public static void MakeChecklist(List list)
    {
        list.Tag = ChecklistTag;
        list.MarkerStyle = TextMarkerStyle.None;
        list.Padding = new Thickness(0);
        EnsureCheckBoxes(list);
    }

    public static void EnsureCheckBoxes(List list)
    {
        foreach (var item in list.ListItems)
        {
            if (item.Blocks.FirstBlock is not Paragraph paragraph) continue;
            if (IsCheckBox(paragraph.Inlines.FirstInline)) continue;
            var box = NewCheckBox(false);
            if (paragraph.Inlines.FirstInline is { } first) paragraph.Inlines.InsertBefore(first, box);
            else paragraph.Inlines.Add(box);
        }
    }

    public static IEnumerable<Paragraph> AllParagraphs(IEnumerable<Block> blocks)
    {
        foreach (var block in blocks)
        {
            switch (block)
            {
                case Paragraph paragraph:
                    yield return paragraph;
                    break;
                case List list:
                    foreach (var item in list.ListItems)
                    foreach (var inner in AllParagraphs(item.Blocks))
                        yield return inner;
                    break;
                case Section section:
                    foreach (var inner in AllParagraphs(section.Blocks))
                        yield return inner;
                    break;
            }
        }
    }

    public static IEnumerable<List> AllLists(IEnumerable<Block> blocks)
    {
        foreach (var block in blocks)
        {
            switch (block)
            {
                case List list:
                    yield return list;
                    foreach (var item in list.ListItems)
                    foreach (var inner in AllLists(item.Blocks))
                        yield return inner;
                    break;
                case Section section:
                    foreach (var inner in AllLists(section.Blocks))
                        yield return inner;
                    break;
            }
        }
    }

    /// <summary>Картинка заметки. Имя файла хранится в Tag, чтобы записать его обратно в HTML.</summary>
    public static Image NewImage(string imagesFolder, string name, double? width)
    {
        var image = new Image { Tag = name, Stretch = Stretch.Uniform, Cursor = System.Windows.Input.Cursors.Arrow };
        try
        {
            var path = Path.Combine(imagesFolder, name);
            if (File.Exists(path))
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri(path);
                bitmap.CacheOption = BitmapCacheOption.OnLoad; // файл не остаётся занятым
                bitmap.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
                bitmap.EndInit();
                bitmap.Freeze();
                image.Source = bitmap;
                image.Width = width is > 0 ? width.Value : Math.Min(bitmap.Width, DefaultImageWidth);
                return image;
            }
        }
        catch (Exception ex) when (ex is IOException or NotSupportedException or UnauthorizedAccessException
                                       or InvalidOperationException or FileFormatException)
        {
            // ниже покажем пустое место, а ссылка на файл сохранится
        }

        image.Width = width is > 0 ? width.Value : 120;
        image.Height = 60;
        image.ToolTip = "Изображение недоступно";
        return image;
    }

    public static string? ImageName(Image image) =>
        image.Tag is string name && System.Text.RegularExpressions.Regex.IsMatch(name, @"^[A-Za-z0-9]+\.(png|jpg|gif|webp|bmp)$")
            ? name
            : null;

    public static string ImageUrl(string name) => ImageService.UrlPrefix + name;

    private static Brush Freeze(SolidColorBrush brush)
    {
        brush.Freeze();
        return brush;
    }
}

using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Navigation;
using System.Windows.Threading;
using NotesApp.Core.Services;
using NotesApp.Ui.Services;

namespace NotesApp.Ui.Editor;

/// <summary>Встроенный редактор заметок на RichTextBox. Хранит заметку как HTML того же вида, что и раньше.</summary>
public partial class EditorView : UserControl, IEditorHost
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(400) };
    private string _imagesFolder = "";
    private long _noteId;
    private bool _loading;
    private bool _dirty;
    private string _lastHtml = "";
    private Image? _contextImage;

#pragma warning disable CS0067 // Reloaded нужен интерфейсу, встроенный редактор не перезагружается
    public event Action<long, string, string>? ContentChanged;
    public event Action<string>? CommandRequested;
    public event Action<long, IReadOnlyList<string>>? FilesReceived;
    public event Action<long, byte[]>? ImageReceived;
    public event Action<string>? LinkRequested;
    public event Action<string>? Warning;
    public event Action? Reloaded;
#pragma warning restore CS0067

    public EditorView()
    {
        InitializeComponent();
        Box.Document = NewEmpty();
        Box.ContextMenu = BuildTextMenu();
        _timer.Tick += (_, _) =>
        {
            _timer.Stop();
            if (Capture() is { } change) ContentChanged?.Invoke(change.NoteId, change.Html, change.Text);
        };

        Box.TextChanged += (_, _) =>
        {
            if (_loading || _noteId == 0) return;
            MarkDirty();
            Dispatcher.BeginInvoke(DispatcherPriority.Background, NormalizeChecklists);
        };
        Box.AddHandler(CommandManager.PreviewExecutedEvent, new ExecutedRoutedEventHandler((_, _) => MarkDirty()));
        Box.AddHandler(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, new RoutedEventHandler((_, e) =>
        {
            if (e.OriginalSource is CheckBox) MarkDirty(); // флажок списка задач
        }));
        Box.AddHandler(Hyperlink.RequestNavigateEvent, new RequestNavigateEventHandler((_, e) =>
        {
            e.Handled = true; // в изменяемом тексте ссылка открывается по Ctrl+щелчок
            LinkRequested?.Invoke(e.Uri.AbsoluteUri);
        }));
        Box.LostKeyboardFocus += (_, _) => FlushNow();

        // Подчёркивание делаем сами, чтобы оно не стирало зачёркивание.
        var underline = new CommandBinding(EditingCommands.ToggleUnderline);
        underline.PreviewCanExecute += (_, e) => { e.CanExecute = !Box.IsReadOnly; e.Handled = true; };
        underline.PreviewExecuted += (_, e) => { ToggleDecoration(TextDecorationLocation.Underline); e.Handled = true; };
        Box.CommandBindings.Add(underline);

        DataObject.AddPastingHandler(Box, OnPasting);
        Box.PreviewDragOver += OnDragOver;
        Box.PreviewDragEnter += OnDragOver;
        Box.PreviewDrop += OnDrop;
        Box.PreviewKeyDown += OnKeyDown;
        Box.PreviewMouseRightButtonDown += OnRightDown;
    }

    public void Configure(string imagesFolder) => _imagesFolder = imagesFolder;

    // ---------- IEditorHost ----------

    public Task InitializeAsync() => Task.CompletedTask;

    public Task LoadNoteAsync(long noteId, string html)
    {
        _timer.Stop();
        _loading = true;
        try
        {
            var document = new HtmlDocumentReader(_imagesFolder).Read(html);
            Box.Document = document;
            _noteId = noteId;
            _lastHtml = HtmlDocumentWriter.ToHtml(document);
            _dirty = false;
            Box.CaretPosition = document.ContentStart;
        }
        finally
        {
            _loading = false;
        }

        return Task.CompletedTask;
    }

    public Task UnloadAsync()
    {
        _timer.Stop();
        _loading = true;
        try
        {
            _noteId = 0;
            _dirty = false;
            _lastHtml = "";
            Box.Document = NewEmpty();
        }
        finally
        {
            _loading = false;
        }

        return Task.CompletedTask;
    }

    public Task<EditorChange?> TakePendingAsync()
    {
        _timer.Stop();
        return Task.FromResult(Capture());
    }

    public Task SetEditableAsync(bool editable)
    {
        Box.IsReadOnly = !editable;
        Toolbar.IsEnabled = editable;
        return Task.CompletedTask;
    }

    public Task InsertImageAsync(long noteId, string url)
    {
        if (noteId != _noteId || !url.StartsWith(ImageService.UrlPrefix, StringComparison.Ordinal)) return Task.CompletedTask;
        var image = DocumentStyles.NewImage(_imagesFolder, url[ImageService.UrlPrefix.Length..], null);
        var position = Box.CaretPosition.GetInsertionPosition(LogicalDirection.Forward);
        _ = new InlineUIContainer(image, position);
        MarkDirty();
        return Task.CompletedTask;
    }

    public Task SetThemeAsync(bool dark) => Task.CompletedTask; // цвета берутся из ресурсов темы

    public Task<string> GetTextAsync() => Task.FromResult(HtmlDocumentWriter.ToText(Box.Document));

    public Task<bool> PrintAsync(string title, IReadOnlyList<string> attachmentLines)
    {
        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true) return Task.FromResult(false);

        // Печатаем копию на белом фоне, чтобы тёмная тема не попала на бумагу.
        var copy = new HtmlDocumentReader(_imagesFolder).Read(HtmlDocumentWriter.ToHtml(Box.Document));
        copy.Foreground = Brushes.Black;
        copy.Background = Brushes.White;
        copy.FontFamily = Box.FontFamily;
        copy.FontSize = 14;
        copy.PagePadding = new Thickness(48);
        copy.PageWidth = dialog.PrintableAreaWidth;
        copy.PageHeight = dialog.PrintableAreaHeight;
        copy.ColumnWidth = dialog.PrintableAreaWidth;

        copy.Blocks.InsertBefore(copy.Blocks.FirstBlock,
            new Paragraph(new Run(title)) { FontSize = 26, FontWeight = FontWeights.Bold });
        if (attachmentLines.Count > 0)
        {
            copy.Blocks.Add(new Paragraph(new Run("Вложения")) { FontWeight = FontWeights.Bold, Margin = new Thickness(0, 16, 0, 4) });
            foreach (var line in attachmentLines) copy.Blocks.Add(new Paragraph(new Run(line)) { Margin = new Thickness(0, 0, 0, 2) });
        }

        dialog.PrintDocument(((IDocumentPaginatorSource)copy).DocumentPaginator, title);
        return Task.FromResult(true);
    }

    public new void Focus() => Box.Focus();

    // ---------- сохранение ----------

    private static FlowDocument NewEmpty() => new(DocumentStyles.NewParagraph()) { PagePadding = new Thickness(12, 8, 12, 8) };

    private void MarkDirty()
    {
        if (_loading || _noteId == 0) return;
        _dirty = true;
        _timer.Stop();
        _timer.Start();
    }

    private void FlushNow()
    {
        _timer.Stop();
        if (Capture() is { } change) ContentChanged?.Invoke(change.NoteId, change.Html, change.Text);
    }

    private EditorChange? Capture()
    {
        if (!_dirty || _noteId == 0) return null;
        _dirty = false;
        var html = HtmlDocumentWriter.ToHtml(Box.Document);
        if (html == _lastHtml) return null; // реального изменения не было
        _lastHtml = html;
        return new EditorChange(_noteId, html, HtmlDocumentWriter.ToText(Box.Document));
    }

    // ---------- оформление ----------

    private void ToggleDecoration(TextDecorationLocation location)
    {
        var current = Box.Selection.GetPropertyValue(Inline.TextDecorationsProperty) as TextDecorationCollection;
        var next = new TextDecorationCollection(current ?? new TextDecorationCollection());
        var has = current is not null && current.Any(d => d.Location == location);
        if (has)
        {
            foreach (var d in next.Where(d => d.Location == location).ToList()) next.Remove(d);
        }
        else next.Add(new TextDecoration { Location = location });

        Box.Selection.ApplyPropertyValue(Inline.TextDecorationsProperty, next);
        Box.Focus();
        MarkDirty();
    }

    private void OnStrike(object sender, RoutedEventArgs e) => ToggleDecoration(TextDecorationLocation.Strikethrough);

    private void SetBlock(string? tag)
    {
        var selection = Box.Selection;
        foreach (var paragraph in DocumentStyles.AllParagraphs(Box.Document.Blocks))
            if (paragraph.ContentStart.CompareTo(selection.End) <= 0 && paragraph.ContentEnd.CompareTo(selection.Start) >= 0)
                DocumentStyles.ApplyBlockTag(paragraph, tag);
        Box.Focus();
        MarkDirty();
    }

    private void OnH1(object sender, RoutedEventArgs e) => SetBlock("h1");
    private void OnH2(object sender, RoutedEventArgs e) => SetBlock("h2");
    private void OnPlain(object sender, RoutedEventArgs e) => SetBlock(null);

    private void OnColor(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu();
        void Add(string name, string? hex)
        {
            var item = new MenuItem { Header = name };
            if (hex is not null) item.Foreground = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            item.Click += (_, _) => ApplyColor(hex);
            menu.Items.Add(item);
        }

        Add("Обычный", null);
        Add("Красный", "#E5484D");
        Add("Оранжевый", "#F5A524");
        Add("Зелёный", "#30A46C");
        Add("Синий", "#3B82F6");
        Add("Фиолетовый", "#8E4EC6");
        Add("Серый", "#8B8D98");
        menu.PlacementTarget = (UIElement)sender;
        menu.IsOpen = true;
    }

    private void ApplyColor(string? hex)
    {
        try
        {
            Box.Selection.ApplyPropertyValue(TextElement.ForegroundProperty, hex is null
                ? DependencyProperty.UnsetValue
                : new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex)));
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            Warning?.Invoke("Не удалось изменить цвет: " + ex.Message);
        }

        Box.Focus();
        MarkDirty();
    }

    private void OnClearFormat(object sender, RoutedEventArgs e)
    {
        try
        {
            var selection = Box.Selection;
            foreach (var property in new[]
                     {
                         TextElement.FontWeightProperty, TextElement.FontStyleProperty,
                         TextElement.ForegroundProperty, Inline.TextDecorationsProperty
                     })
                selection.ApplyPropertyValue(property, DependencyProperty.UnsetValue);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException)
        {
            Warning?.Invoke("Не удалось убрать оформление: " + ex.Message);
        }

        Box.Focus();
        MarkDirty();
    }

    // ---------- списки ----------

    private List? CurrentList() => Box.CaretPosition.Paragraph?.Parent is ListItem { Parent: List list } ? list : null;

    private static void RemoveCheckboxes(List list)
    {
        foreach (var item in list.ListItems)
            if (item.Blocks.FirstBlock is Paragraph { Inlines.FirstInline: { } first } paragraph && DocumentStyles.IsCheckBox(first))
                paragraph.Inlines.Remove(first);
        list.Tag = null;
        list.ClearValue(List.PaddingProperty);
    }

    private void ToggleList(TextMarkerStyle style, RoutedCommand command)
    {
        if (CurrentList() is { } list && list.Tag as string == DocumentStyles.ChecklistTag)
        {
            RemoveCheckboxes(list);
            list.MarkerStyle = style;
        }
        else command.Execute(null, Box);

        Box.Focus();
        MarkDirty();
    }

    private void OnBullets(object sender, RoutedEventArgs e) => ToggleList(TextMarkerStyle.Disc, EditingCommands.ToggleBullets);
    private void OnNumbers(object sender, RoutedEventArgs e) => ToggleList(TextMarkerStyle.Decimal, EditingCommands.ToggleNumbering);

    private void OnChecklist(object sender, RoutedEventArgs e)
    {
        if (CurrentList() is { } existing)
        {
            if (existing.Tag as string == DocumentStyles.ChecklistTag)
            {
                // Из списка задач возвращаем маркированный список, повторное нажатие «Список» уберёт его совсем.
                RemoveCheckboxes(existing);
                existing.MarkerStyle = TextMarkerStyle.Disc;
            }
            else DocumentStyles.MakeChecklist(existing);
        }
        else
        {
            EditingCommands.ToggleBullets.Execute(null, Box);
            if (CurrentList() is { } created) DocumentStyles.MakeChecklist(created);
        }

        Box.Focus();
        MarkDirty();
    }

    /// <summary>Новый пункт, появившийся по Enter, не имеет флажка: добавляем его.</summary>
    private void NormalizeChecklists()
    {
        if (_loading) return;
        var caretParagraph = Box.CaretPosition.Paragraph;
        var changed = false;
        foreach (var list in DocumentStyles.AllLists(Box.Document.Blocks))
        {
            if (list.Tag as string != DocumentStyles.ChecklistTag) continue;
            var before = list.ListItems.Count(i => i.Blocks.FirstBlock is Paragraph p && DocumentStyles.IsCheckBox(p.Inlines.FirstInline));
            if (before == list.ListItems.Count) continue;
            DocumentStyles.EnsureCheckBoxes(list);
            changed = true;
        }

        // Курсор должен остаться после флажка, а не перед ним.
        if (changed && caretParagraph is { Parent: ListItem } && caretParagraph.Inlines.Count == 1 &&
            DocumentStyles.IsCheckBox(caretParagraph.Inlines.FirstInline))
            Box.CaretPosition = caretParagraph.ContentEnd;
    }

    private void OnKeyDown(object sender, KeyEventArgs e)
    {
        // Enter на пустом последнем пункте списка задач выводит из списка.
        if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None) return;
        if (Box.CaretPosition.Paragraph is not { Parent: ListItem { Parent: List list } item } paragraph) return;
        if (list.Tag as string != DocumentStyles.ChecklistTag) return;
        if (paragraph.Inlines.Count != 1 || !DocumentStyles.IsCheckBox(paragraph.Inlines.FirstInline)) return;
        if (item != list.ListItems.LastListItem) return;

        var next = DocumentStyles.NewParagraph();
        var siblings = list.SiblingBlocks;
        list.ListItems.Remove(item);
        siblings.InsertAfter(list, next);
        if (list.ListItems.Count == 0) siblings.Remove(list);
        Box.CaretPosition = next.ContentStart;
        e.Handled = true;
        MarkDirty();
    }

    // ---------- вставка, перетаскивание, меню ----------

    private void OnCommand(object sender, RoutedEventArgs e)
    {
        if (sender is FrameworkElement { Tag: string name }) CommandRequested?.Invoke(name);
    }

    private void OnPasting(object sender, DataObjectPastingEventArgs e)
    {
        try
        {
            var data = e.DataObject;
            if (data.GetDataPresent(DataFormats.FileDrop) && data.GetData(DataFormats.FileDrop) is string[] files && files.Length > 0)
            {
                e.CancelCommand();
                FilesReceived?.Invoke(_noteId, files);
            }
            else if (data.GetDataPresent(DataFormats.UnicodeText) && data.GetData(DataFormats.UnicodeText) is string text)
            {
                // Вставляем только текст: чужое оформление и скрипты в заметку не попадают.
                e.CancelCommand();
                Box.Selection.Text = text.Replace("\r\n", "\n");
                Box.CaretPosition = Box.Selection.End;
            }
            else if (data.GetDataPresent(DataFormats.Bitmap) && data.GetData(DataFormats.Bitmap) is BitmapSource bitmap)
            {
                e.CancelCommand();
                ImageReceived?.Invoke(_noteId, PngEncoder.Encode(bitmap));
            }
            else e.CancelCommand();
        }
        catch (Exception ex) when (ex is System.Runtime.InteropServices.ExternalException or InvalidOperationException)
        {
            e.CancelCommand();
            Warning?.Invoke("Не удалось вставить из буфера обмена: " + ex.Message);
        }
    }

    private void OnDragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        e.Effects = _noteId != 0 && !Box.IsReadOnly ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
        e.Handled = true;
        var id = _noteId;
        if (id == 0) return;
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => FilesReceived?.Invoke(id, paths)));
    }

    private void OnRightDown(object sender, MouseButtonEventArgs e)
    {
        _contextImage = FindImage(e.OriginalSource as DependencyObject);
        Box.ContextMenu = _contextImage is null || Box.IsReadOnly ? BuildTextMenu() : BuildImageMenu(_contextImage);
    }

    /// <summary>Своё меню вместо системного: системное остаётся светлым в тёмной теме.</summary>
    private ContextMenu BuildTextMenu()
    {
        var menu = new ContextMenu();
        foreach (var (name, command) in new[]
                 {
                     ("Вырезать", ApplicationCommands.Cut), ("Копировать", ApplicationCommands.Copy),
                     ("Вставить", ApplicationCommands.Paste), ("Выделить всё", ApplicationCommands.SelectAll)
                 })
            menu.Items.Add(new MenuItem { Header = name, Command = command, CommandTarget = Box });
        return menu;
    }

    private static Image? FindImage(DependencyObject? source)
    {
        while (source is not null)
        {
            if (source is Image image) return image;
            source = source is Visual or System.Windows.Media.Media3D.Visual3D
                ? VisualTreeHelper.GetParent(source)
                : LogicalTreeHelper.GetParent(source);
        }

        return null;
    }

    private ContextMenu BuildImageMenu(Image image)
    {
        var menu = new ContextMenu();
        var natural = (image.Source as BitmapSource)?.Width ?? 400;
        foreach (var percent in new[] { 25, 50, 75, 100 })
        {
            var item = new MenuItem { Header = $"Размер {percent}%" };
            item.Click += (_, _) =>
            {
                image.Width = Math.Max(24, Math.Round(natural * percent / 100.0));
                image.ClearValue(FrameworkElement.HeightProperty);
                MarkDirty();
            };
            menu.Items.Add(item);
        }

        menu.Items.Add(new Separator());
        var remove = new MenuItem { Header = "Удалить картинку" };
        remove.Click += (_, _) =>
        {
            if (LogicalTreeHelper.GetParent(image) is InlineUIContainer container)
            {
                if (container.Parent is Paragraph paragraph) paragraph.Inlines.Remove(container);
                else if (container.Parent is Span span) span.Inlines.Remove(container);
                MarkDirty();
            }
        };
        menu.Items.Add(remove);
        return menu;
    }
}

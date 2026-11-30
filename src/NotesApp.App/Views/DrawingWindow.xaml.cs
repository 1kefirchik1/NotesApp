using System.Windows;
using System.Windows.Controls;
using System.Windows.Ink;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NotesApp.Ui.Services;

namespace NotesApp.Ui.Views;

public partial class DrawingWindow : Window
{
    private static readonly string[] Swatches =
        ["#1C1C1E", "#E5484D", "#F5A524", "#30A46C", "#3B82F6", "#8E4EC6"];

    private bool _saved;

    public DrawingWindow()
    {
        InitializeComponent();
        foreach (var hex in Swatches)
        {
            var color = (Color)ColorConverter.ConvertFromString(hex);
            var button = new Button
            {
                Width = 26, Height = 26, Margin = new Thickness(2), Tag = color,
                Background = new SolidColorBrush(color), ToolTip = hex,
                Template = SwatchTemplate()
            };
            button.Click += OnColor;
            Palette.Children.Add(button);
        }

        Ink.DefaultDrawingAttributes = new DrawingAttributes
        {
            Color = (Color)ColorConverter.ConvertFromString(Swatches[0]),
            Width = 4, Height = 4, FitToCurve = true
        };

        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Z && Keyboard.Modifiers == ModifierKeys.Control) Undo();
        };
    }

    public byte[]? Result { get; private set; }

    private static ControlTemplate SwatchTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(13));
        border.SetValue(Border.BorderThicknessProperty, new Thickness(1));
        border.SetValue(Border.BorderBrushProperty, Brushes.Gray);
        border.SetValue(Border.BackgroundProperty,
            new TemplateBindingExtension(Control.BackgroundProperty));
        return new ControlTemplate(typeof(Button)) { VisualTree = border };
    }

    private void OnColor(object sender, RoutedEventArgs e)
    {
        Ink.DefaultDrawingAttributes.Color = (Color)((Button)sender).Tag;
        PenMode.IsChecked = true;
    }

    private void OnModeChanged(object sender, RoutedEventArgs e) => ApplyTool();

    private void OnThicknessChanged(object sender, RoutedPropertyChangedEventArgs<double> e) => ApplyTool();

    private void ApplyTool()
    {
        // События приходят ещё во время загрузки XAML, когда часть элементов не создана.
        if (Ink is null || SizeSlider is null || EraserMode is null) return;

        var size = SizeSlider.Value;
        Ink.DefaultDrawingAttributes.Width = size;
        Ink.DefaultDrawingAttributes.Height = size;

        // Новый размер ластика применяется только после переключения режима.
        Ink.EditingMode = InkCanvasEditingMode.None;
        var eraser = Math.Max(8, size * 2);
        Ink.EraserShape = new EllipseStylusShape(eraser, eraser);
        Ink.EditingMode = EraserMode.IsChecked == true
            ? InkCanvasEditingMode.EraseByPoint
            : InkCanvasEditingMode.Ink;
    }

    private void Undo()
    {
        if (Ink.Strokes.Count > 0) Ink.Strokes.RemoveAt(Ink.Strokes.Count - 1);
    }

    private void OnUndo(object sender, RoutedEventArgs e) => Undo();

    private void OnClear(object sender, RoutedEventArgs e)
    {
        if (Ink.Strokes.Count == 0) return;
        if (MessageBox.Show(this, "Стереть весь рисунок?", Title, MessageBoxButton.YesNo) == MessageBoxResult.Yes)
            Ink.Strokes.Clear();
    }

    private void OnInsert(object sender, RoutedEventArgs e)
    {
        if (Ink.Strokes.Count == 0)
        {
            MessageBox.Show(this, "Рисунок пустой.", Title);
            return;
        }

        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            context.DrawRectangle(Brushes.White, null, new Rect(0, 0, Ink.Width, Ink.Height));
            Ink.Strokes.Draw(context);
        }

        var bitmap = new RenderTargetBitmap((int)Ink.Width, (int)Ink.Height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        Result = PngEncoder.Encode(bitmap);
        _saved = true;
        DialogResult = true;
    }

    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        if (!_saved && Ink.Strokes.Count > 0 &&
            MessageBox.Show(this, "Закрыть без вставки? Рисунок пропадёт.", Title,
                MessageBoxButton.YesNo) != MessageBoxResult.Yes)
            e.Cancel = true;
        base.OnClosing(e);
    }
}

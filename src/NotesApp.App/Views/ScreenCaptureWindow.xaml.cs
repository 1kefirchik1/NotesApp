using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NotesApp.Ui.Views;

public partial class ScreenCaptureWindow : Window
{
    private static readonly IntPtr TopMost = new(-1);
    private const uint ShowWindowFlag = 0x40;

    [DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height,
        uint flags);

    private readonly BitmapSource _image;
    private readonly Int32Rect _bounds;
    private Point? _start;

    public ScreenCaptureWindow(BitmapSource image, Int32Rect bounds)
    {
        InitializeComponent();
        _image = image;
        _bounds = bounds;
        Screenshot.Source = image;

        // Позиция задаётся в физических пикселях, чтобы масштаб мониторов не сдвигал окно.
        SourceInitialized += (_, _) => Cover();
        ContentRendered += (_, _) =>
        {
            Cover();
            Activate();
        };
        Root.SizeChanged += (_, _) => Draw(null);
    }

    public BitmapSource? Selection { get; private set; }

    private void Cover() => SetWindowPos(new WindowInteropHelper(this).Handle, TopMost,
        _bounds.X, _bounds.Y, _bounds.Width, _bounds.Height, ShowWindowFlag);

    private void Draw(Rect? selection)
    {
        Geometry shade = new RectangleGeometry(new Rect(0, 0, Root.ActualWidth, Root.ActualHeight));
        if (selection is { } rect)
        {
            shade = new CombinedGeometry(GeometryCombineMode.Exclude, shade, new RectangleGeometry(rect));
            Canvas.SetLeft(Frame, rect.X);
            Canvas.SetTop(Frame, rect.Y);
            Frame.Width = rect.Width;
            Frame.Height = rect.Height;
        }

        Frame.Visibility = selection is null ? Visibility.Collapsed : Visibility.Visible;
        Shade.Data = shade;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        _start = e.GetPosition(Root);
        CaptureMouse();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (_start is { } start) Draw(new Rect(start, e.GetPosition(Root)));
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        if (_start is not { } start) return;
        _start = null;
        ReleaseMouseCapture();

        var rect = Rect.Intersect(new Rect(start, e.GetPosition(Root)),
            new Rect(0, 0, Root.ActualWidth, Root.ActualHeight));
        if (rect.IsEmpty || rect.Width < 4 || rect.Height < 4)
        {
            Draw(null);
            return;
        }

        // Переводим координаты окна в пиксели снимка.
        var scaleX = _image.PixelWidth / Root.ActualWidth;
        var scaleY = _image.PixelHeight / Root.ActualHeight;
        var x = Math.Clamp((int)Math.Round(rect.X * scaleX), 0, _image.PixelWidth - 1);
        var y = Math.Clamp((int)Math.Round(rect.Y * scaleY), 0, _image.PixelHeight - 1);
        var width = Math.Clamp((int)Math.Round(rect.Width * scaleX), 1, _image.PixelWidth - x);
        var height = Math.Clamp((int)Math.Round(rect.Height * scaleY), 1, _image.PixelHeight - y);

        Selection = new CroppedBitmap(_image, new Int32Rect(x, y, width, height));
        DialogResult = true;
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e) => DialogResult = false;

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape) DialogResult = false;
    }
}

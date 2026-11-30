using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using NotesApp.Ui.Views;

namespace NotesApp.Ui.Services;

/// <summary>Снимок области экрана: сначала "замораживаем" все мониторы, потом пользователь выделяет часть.</summary>
public sealed class ScreenCaptureService
{
    private const int VirtualScreenX = 76;
    private const int VirtualScreenY = 77;
    private const int VirtualScreenWidth = 78;
    private const int VirtualScreenHeight = 79;
    private const int SourceCopy = 0x00CC0020;
    private const int CaptureBlt = 0x40000000;

    [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
    [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);
    [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr handle);
    [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);
    [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);

    [DllImport("gdi32.dll", SetLastError = true)]
    private static extern bool BitBlt(IntPtr target, int x, int y, int width, int height,
        IntPtr source, int sourceX, int sourceY, int operation);

    /// <summary>Возвращает PNG выделенной области или null, если пользователь отменил.</summary>
    public async Task<byte[]?> CaptureRegionAsync(Window owner)
    {
        owner.Hide();
        try
        {
            await Task.Delay(350); // ждём, пока окно исчезнет с экрана
            var bounds = new Int32Rect(
                GetSystemMetrics(VirtualScreenX), GetSystemMetrics(VirtualScreenY),
                GetSystemMetrics(VirtualScreenWidth), GetSystemMetrics(VirtualScreenHeight));

            var overlay = new ScreenCaptureWindow(Grab(bounds), bounds);
            return overlay.ShowDialog() == true && overlay.Selection is { } selection
                ? PngEncoder.Encode(selection)
                : null;
        }
        finally
        {
            owner.Show();
            owner.Activate();
        }
    }

    private static BitmapSource Grab(Int32Rect area)
    {
        var screen = GetDC(IntPtr.Zero);
        var memory = CreateCompatibleDC(screen);
        var bitmap = CreateCompatibleBitmap(screen, area.Width, area.Height);
        try
        {
            if (screen == IntPtr.Zero || memory == IntPtr.Zero || bitmap == IntPtr.Zero)
                throw new InvalidOperationException("Не удалось получить изображение экрана.");

            var previous = SelectObject(memory, bitmap);
            var copied = BitBlt(memory, 0, 0, area.Width, area.Height, screen, area.X, area.Y,
                SourceCopy | CaptureBlt);
            var error = Marshal.GetLastWin32Error();
            SelectObject(memory, previous);
            if (!copied) throw new Win32Exception(error);

            var source = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            // Bgr24 убирает случайный альфа-канал, из-за которого PNG мог стать прозрачным.
            var opaque = new FormatConvertedBitmap(source, PixelFormats.Bgr24, null, 0);
            var result = new WriteableBitmap(opaque);
            result.Freeze();
            return result;
        }
        finally
        {
            DeleteObject(bitmap);
            DeleteDC(memory);
            _ = ReleaseDC(IntPtr.Zero, screen);
        }
    }
}

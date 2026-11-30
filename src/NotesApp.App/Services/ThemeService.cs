using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace NotesApp.Ui.Services;

public sealed class ThemeService
{
    private const int DwmUseImmersiveDarkMode = 20;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

    public bool IsDark { get; private set; }

    public void Apply(bool dark)
    {
        IsDark = dark;
        var name = dark ? "Dark" : "Light";
        Application.Current.Resources.MergedDictionaries[0] = new ResourceDictionary
        {
            Source = new Uri($"pack://application:,,,/NotesApp;component/Themes/{name}.xaml")
        };

        foreach (Window window in Application.Current.Windows) ApplyTitleBar(window);
    }

    /// <summary>Тёмный заголовок окна. На старых сборках Windows 10 вызов просто ничего не делает.</summary>
    public void ApplyTitleBar(Window window)
    {
        var handle = new WindowInteropHelper(window).Handle;
        if (handle == IntPtr.Zero) return;
        var value = IsDark ? 1 : 0;
        _ = DwmSetWindowAttribute(handle, DwmUseImmersiveDarkMode, ref value, sizeof(int));
    }
}

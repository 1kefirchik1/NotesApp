using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NotesApp.Ui.Services;

/// <summary>Системные значки типов файлов (по расширению).</summary>
public sealed class FileIconProvider
{
    private const uint FlagIcon = 0x100;
    private const uint FlagUseFileAttributes = 0x10;
    private const uint AttributeNormal = 0x80;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShellFileInfo
    {
        public IntPtr Icon;
        public int IconIndex;
        public uint Attributes;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string DisplayName;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)] public string TypeName;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr SHGetFileInfo(string path, uint attributes, ref ShellFileInfo info,
        uint size, uint flags);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(IntPtr icon);

    private readonly Dictionary<string, ImageSource?> _cache = new(StringComparer.OrdinalIgnoreCase);

    public ImageSource? GetIcon(string fileName)
    {
        var extension = Path.GetExtension(fileName);
        if (_cache.TryGetValue(extension, out var cached)) return cached;

        var info = new ShellFileInfo();
        SHGetFileInfo("file" + extension, AttributeNormal, ref info, (uint)Marshal.SizeOf<ShellFileInfo>(),
            FlagIcon | FlagUseFileAttributes);

        ImageSource? image = null;
        if (info.Icon != IntPtr.Zero)
        {
            try
            {
                image = Imaging.CreateBitmapSourceFromHIcon(info.Icon, Int32Rect.Empty,
                    BitmapSizeOptions.FromEmptyOptions());
                image.Freeze();
            }
            finally
            {
                DestroyIcon(info.Icon);
            }
        }

        return _cache[extension] = image;
    }
}

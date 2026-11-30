using System.IO;
using System.Windows.Media.Imaging;

namespace NotesApp.Ui.Services;

public static class PngEncoder
{
    public static byte[] Encode(BitmapSource image)
    {
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(image));
        using var stream = new MemoryStream();
        encoder.Save(stream);
        return stream.ToArray();
    }
}

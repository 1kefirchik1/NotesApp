using System.Text.RegularExpressions;
using NotesApp.Core.Abstractions;

namespace NotesApp.Core.Services;

/// <summary>Проверка и сохранение картинок, которые вставляются в текст заметки.</summary>
public sealed partial class ImageService(IFileStore files)
{
    /// <summary>Виртуальный адрес папки images/ внутри редактора.</summary>
    public const string UrlPrefix = "https://images.notes.example/";

    public const long MaxImageBytes = 50 * 1024 * 1024;

    [GeneratedRegex(@"https://images\.notes\.example/([A-Za-z0-9]+\.(?:png|jpg|gif|webp|bmp))")]
    private static partial Regex ImageUrlRegex();

    public static Regex UrlPattern => ImageUrlRegex();

    /// <summary>Формат определяется по содержимому файла, а не по расширению.</summary>
    public static string? DetectExtension(ReadOnlySpan<byte> data)
    {
        if (data.StartsWith((ReadOnlySpan<byte>)[0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A])) return ".png";
        if (data.StartsWith((ReadOnlySpan<byte>)[0xFF, 0xD8, 0xFF])) return ".jpg";
        if (data.StartsWith("GIF87a"u8) || data.StartsWith("GIF89a"u8)) return ".gif";
        if (data.Length >= 12 && data.StartsWith("RIFF"u8) && data[8..12].SequenceEqual("WEBP"u8)) return ".webp";
        if (data.Length >= 26 && data.StartsWith("BM"u8)) return ".bmp";
        return null;
    }

    public static IReadOnlyCollection<string> FindImageNames(string html) =>
        ImageUrlRegex().Matches(html).Select(m => m.Groups[1].Value).Distinct().ToArray();

    /// <summary>Сохраняет картинку и возвращает её адрес для редактора.</summary>
    public string Save(byte[] data)
    {
        if (data.Length == 0) throw new InvalidDataException("Картинка пустая.");
        if (data.Length > MaxImageBytes)
            throw new InvalidDataException("Картинка больше 50 МБ. Прикрепите её как файл.");

        var extension = DetectExtension(data)
            ?? throw new InvalidDataException("Формат не поддерживается. Подходят PNG, JPEG, GIF, WEBP и BMP.");

        return UrlPrefix + files.SaveImage(data, extension);
    }

    public string SaveFromFile(string path)
    {
        var info = new FileInfo(path);
        if (!info.Exists) throw new FileNotFoundException("Файл не найден.", path);
        if (info.Length > MaxImageBytes)
            throw new InvalidDataException("Картинка больше 50 МБ. Прикрепите её как файл.");
        return Save(File.ReadAllBytes(path));
    }

    /// <summary>Годится ли файл для вставки в текст (иначе его нужно прикрепить).</summary>
    public static bool IsInlineImage(string path)
    {
        try
        {
            using var stream = File.OpenRead(path);
            if (stream.Length > MaxImageBytes) return false;
            Span<byte> header = stackalloc byte[32];
            var read = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
            return DetectExtension(header[..read]) is not null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}

using System.Net;
using System.Text;

namespace NotesApp.Core.Services;

/// <summary>Чтение и запись обычных текстовых файлов.</summary>
public static class TextFiles
{
    /// <summary>Эти расширения открываются как текст. Они же указаны в installer\NotesApp.iss.</summary>
    public static IReadOnlyList<string> Extensions { get; } =
    [
        ".txt", ".md", ".log", ".csv", ".json", ".xml", ".ini", ".cfg", ".conf", ".yaml", ".yml", ".srt"
    ];

    public static bool IsTextName(string fileName) =>
        Extensions.Contains(Path.GetExtension(fileName), StringComparer.OrdinalIgnoreCase);

    /// <summary>Понимает UTF-8, UTF-16 и Windows-1251. null означает, что файл двоичный.</summary>
    public static string? Decode(byte[] data)
    {
        if (data is [0xEF, 0xBB, 0xBF, ..]) return Encoding.UTF8.GetString(data, 3, data.Length - 3);
        if (data is [0xFF, 0xFE, ..]) return Encoding.Unicode.GetString(data, 2, data.Length - 2);
        if (data is [0xFE, 0xFF, ..]) return Encoding.BigEndianUnicode.GetString(data, 2, data.Length - 2);
        if (Array.IndexOf(data, (byte)0) >= 0) return null;

        try
        {
            return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(data);
        }
        catch (DecoderFallbackException)
        {
            // Старые русские файлы из Блокнота обычно записаны в Windows-1251.
            return CodePagesEncodingProvider.Instance.GetEncoding(1251)!.GetString(data);
        }
    }

    /// <summary>Блок pre сохраняет пробелы, отступы и переносы строк как в файле.</summary>
    public static string ToHtml(string text)
    {
        if (text.Length == 0) return "";
        var normalized = text.ReplaceLineEndings("\n");
        // Разбор HTML отбрасывает первый перенос сразу после <pre>, поэтому добавляем запасной.
        var guard = normalized.StartsWith('\n') ? "\n" : "";
        return "<pre>" + guard + WebUtility.HtmlEncode(normalized) + "</pre>";
    }

    public static Task WriteAsync(string path, string text, CancellationToken ct = default)
    {
        var clean = text.Replace('\u00A0', ' ').ReplaceLineEndings("\r\n");
        return File.WriteAllTextAsync(path, clean, new UTF8Encoding(false), ct);
    }
}

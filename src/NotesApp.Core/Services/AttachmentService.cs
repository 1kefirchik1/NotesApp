using NotesApp.Core.Abstractions;
using NotesApp.Core.Models;

namespace NotesApp.Core.Services;

public sealed class AttachmentService(IAttachmentRepository repository, IFileStore files, ICleanupQueue cleanup)
{
    private static readonly HashSet<string> RiskyExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".appref-ms", ".application", ".bat", ".chm", ".cmd", ".com", ".cpl", ".exe", ".gadget", ".hta",
        ".img", ".inf", ".iso", ".jar", ".js", ".jse", ".library-ms", ".lnk", ".msc", ".msi", ".msix",
        ".msp", ".pif", ".ps1", ".psm1", ".py", ".pyw", ".reg", ".scf", ".scr", ".settingcontent-ms",
        ".url", ".vb", ".vbe", ".vbs", ".vhd", ".vhdx", ".ws", ".wsf", ".wsh", ".xll"
    };

    public IReadOnlyList<Attachment> ListForNote(long noteId) => repository.ListForNote(noteId);

    public async Task<Attachment> AddAsync(long noteId, string sourcePath, CancellationToken ct = default)
    {
        if (Directory.Exists(sourcePath))
            throw new InvalidDataException("Папки прикреплять нельзя. Упакуйте папку в архив.");
        if (!File.Exists(sourcePath))
            throw new FileNotFoundException("Файл не найден.", sourcePath);

        var (storedPath, size) = await files.ImportAttachmentAsync(sourcePath, ct);
        try
        {
            return repository.Add(noteId, Path.GetFileName(sourcePath), storedPath, size);
        }
        catch
        {
            // Заметку могли удалить, пока копировался большой файл: копию не оставляем.
            files.TryDelete(StoredFileKind.Attachment, storedPath);
            throw;
        }
    }

    public void SetPinned(Attachment attachment, bool pinned) => repository.SetPinned(attachment.Id, pinned);

    public void Delete(Attachment attachment)
    {
        repository.Delete(attachment);

        // Если файл сейчас открыт, он останется в очереди и удалится при следующем запуске.
        if (files.TryDelete(StoredFileKind.Attachment, attachment.StoredPath))
            cleanup.Remove(StoredFileKind.Attachment, attachment.StoredPath);
    }

    /// <summary>Удаляет несколько вложений. Ошибка на одном файле не мешает остальным.</summary>
    /// <returns>Сколько вложений удалено.</returns>
    public int DeleteMany(IEnumerable<Attachment> items)
    {
        var deleted = 0;
        Exception? first = null;
        foreach (var item in items)
        {
            try
            {
                Delete(item);
                deleted++;
            }
            catch (Exception ex)
            {
                first ??= ex;
            }
        }

        if (first is not null && deleted == 0) throw first;
        return deleted;
    }

    public string GetFullPath(Attachment attachment) =>
        files.GetFullPath(StoredFileKind.Attachment, attachment.StoredPath);

    /// <summary>Такие файлы выполняют код при открытии, поэтому нужно подтверждение.</summary>
    public static bool IsRisky(string fileName) =>
        RiskyExtensions.Contains(Path.GetExtension(fileName.TrimEnd(' ', '.')));

    public static string FormatSize(long bytes)
    {
        string[] units = ["Б", "КБ", "МБ", "ГБ", "ТБ"];
        double value = bytes;
        var unit = 0;
        while (value >= 1024 && unit < units.Length - 1)
        {
            value /= 1024;
            unit++;
        }

        return unit == 0 ? $"{bytes} {units[0]}" : $"{value:0.#} {units[unit]}";
    }
}

using NotesApp.Core.Models;

namespace NotesApp.Core.Abstractions;

public interface IFileStore
{
    /// <summary>Копирует файл в files/ и возвращает относительный путь и размер.</summary>
    Task<(string StoredPath, long SizeBytes)> ImportAttachmentAsync(string sourcePath, CancellationToken ct = default);

    /// <summary>Сохраняет картинку в images/ и возвращает имя файла.</summary>
    string SaveImage(byte[] data, string extension);

    byte[]? TryReadImage(string imageName);
    string GetFullPath(StoredFileKind kind, string storedPath);

    /// <summary>true, если файла больше нет; false, если удалить не получилось (например, открыт).</summary>
    bool TryDelete(StoredFileKind kind, string storedPath);
}

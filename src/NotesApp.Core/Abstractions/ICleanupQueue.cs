using NotesApp.Core.Models;

namespace NotesApp.Core.Abstractions;

/// <summary>Файлы, которые надо удалить с диска. Очередь переживает перезапуск приложения.</summary>
public interface ICleanupQueue
{
    IReadOnlyList<(StoredFileKind Kind, string Path)> Pending();
    void Remove(StoredFileKind kind, string path);
}

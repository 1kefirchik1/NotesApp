using NotesApp.Core.Models;

namespace NotesApp.Core.Abstractions;

public interface INoteRepository
{
    /// <summary>Закреплённые сверху, затем по дате изменения. Пустой запрос возвращает всё.</summary>
    IReadOnlyList<NoteSummary> List(string? query);

    Note? Get(long id);
    Note Create();
    void UpdateTitle(long id, string title);
    void UpdateContent(long id, string html, string plainText);
    void SetPinned(long id, bool pinned);

    /// <summary>Удаляет заметку и в той же транзакции ставит её файлы в очередь на удаление.</summary>
    void Delete(long id, IEnumerable<(StoredFileKind Kind, string Path)> filesToRemove);

    bool IsImageReferenced(string imageName);
}

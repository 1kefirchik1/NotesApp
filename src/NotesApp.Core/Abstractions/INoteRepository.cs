using NotesApp.Core.Models;

namespace NotesApp.Core.Abstractions;

public interface INoteRepository
{
    /// <summary>
    /// Закреплённые сверху, затем по дате изменения. Без запроса показывается выбранная папка
    /// (null: все заметки, 0: заметки без папки), с запросом поиск идёт по всем папкам.
    /// У заметок со скрытым содержимым ищется только по названию.
    /// </summary>
    IReadOnlyList<NoteSummary> List(string? query, long? folderId);

    Note? Get(long id);
    Note Create(long? folderId);
    void UpdateTitle(long id, string title);
    void UpdateContent(long id, string html, string plainText);
    void SetPinned(long id, bool pinned);
    void SetFolder(long id, long? folderId);
    void SetHidden(long id, bool hidden);

    /// <summary>Удаляет заметку и в той же транзакции ставит её файлы в очередь на удаление.</summary>
    void Delete(long id, IEnumerable<(StoredFileKind Kind, string Path)> filesToRemove);

    bool IsImageReferenced(string imageName);
}

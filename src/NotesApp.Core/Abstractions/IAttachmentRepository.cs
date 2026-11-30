using NotesApp.Core.Models;

namespace NotesApp.Core.Abstractions;

public interface IAttachmentRepository
{
    IReadOnlyList<Attachment> ListForNote(long noteId);
    Attachment Add(long noteId, string fileName, string storedPath, long sizeBytes);
    void SetPinned(long attachmentId, bool pinned);

    /// <summary>Удаляет запись и в той же транзакции ставит файл в очередь на удаление.</summary>
    void Delete(Attachment attachment);
}

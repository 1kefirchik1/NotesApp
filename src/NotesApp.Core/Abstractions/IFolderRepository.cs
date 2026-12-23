using NotesApp.Core.Models;

namespace NotesApp.Core.Abstractions;

public interface IFolderRepository
{
    IReadOnlyList<Folder> List();

    /// <exception cref="InvalidOperationException">Папка с таким названием уже есть.</exception>
    Folder Create(string name);

    /// <exception cref="InvalidOperationException">Папка с таким названием уже есть.</exception>
    void Rename(long id, string name);

    /// <summary>Заметки из удаляемой папки не удаляются, а остаются без папки.</summary>
    void Delete(long id);
}

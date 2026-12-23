using NotesApp.Core.Abstractions;
using NotesApp.Core.Models;

namespace NotesApp.Core.Services;

public sealed class FolderService(IFolderRepository folders)
{
    public const int MaxNameLength = 60;

    public IReadOnlyList<Folder> List() => folders.List();

    public Folder Create(string name) => folders.Create(Normalize(name));

    public void Rename(long id, string name) => folders.Rename(id, Normalize(name));

    public void Delete(long id) => folders.Delete(id);

    private static string Normalize(string name)
    {
        var clean = string.Join(' ', name.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (clean.Length == 0) throw new InvalidOperationException("Введите название папки.");
        return clean.Length <= MaxNameLength ? clean : clean[..MaxNameLength];
    }
}

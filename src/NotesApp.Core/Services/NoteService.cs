using NotesApp.Core.Abstractions;
using NotesApp.Core.Models;

namespace NotesApp.Core.Services;

public sealed class NoteService(
    INoteRepository notes,
    IAttachmentRepository attachments,
    IFileStore files,
    ICleanupQueue cleanup)
{
    public const int MaxTitleLength = 300;

    public IReadOnlyList<NoteSummary> List(string? query) => notes.List(query?.Trim());
    public Note? Get(long id) => notes.Get(id);
    public Note Create() => notes.Create();
    public void SetPinned(long id, bool pinned) => notes.SetPinned(id, pinned);

    public void UpdateTitle(long id, string title) => notes.UpdateTitle(id, NormalizeTitle(title));

    public void UpdateContent(long id, string html, string plainText) =>
        notes.UpdateContent(id, html, plainText);

    /// <summary>Заметка с тем же названием и содержимым, чтобы не плодить копии одного файла.</summary>
    public long? FindIdentical(string title, string html) =>
        notes.List(title)
            .Where(n => n.Title == title)
            .Select(n => (long?)n.Id)
            .FirstOrDefault(id => notes.Get(id!.Value)?.Content == html);

    public static string NormalizeTitle(string title)
    {
        var clean = title.ReplaceLineEndings(" ");
        return clean.Length <= MaxTitleLength ? clean : clean[..MaxTitleLength];
    }

    public void Delete(long id)
    {
        var note = notes.Get(id);
        if (note is null) return;

        var doomed = attachments.ListForNote(id)
            .Select(a => (StoredFileKind.Attachment, a.StoredPath))
            .Concat(ImageService.FindImageNames(note.Content).Select(n => (StoredFileKind.Image, n)))
            .ToList();

        notes.Delete(id, doomed);
        RunCleanup();
    }

    /// <summary>
    /// Удаляет с диска файлы из очереди. Картинки, на которые ссылается другая заметка, остаются.
    /// Занятые файлы остаются в очереди до следующего раза.
    /// </summary>
    public void RunCleanup()
    {
        foreach (var (kind, path) in cleanup.Pending())
        {
            if (kind == StoredFileKind.Image && notes.IsImageReferenced(path))
            {
                cleanup.Remove(kind, path);
                continue;
            }

            if (files.TryDelete(kind, path)) cleanup.Remove(kind, path);
        }
    }
}

namespace NotesApp.Core.Services;

public sealed record ImportResult(long NoteId, string Message);

/// <summary>
/// Открытие файла в приложении: текст и картинка попадают внутрь новой заметки,
/// остальные файлы прикрепляются к ней. Исходный файл не изменяется.
/// </summary>
public sealed class FileImportService(NoteService notes, AttachmentService attachments, ImageService images)
{
    public const long MaxTextBytes = 2 * 1024 * 1024;

    public async Task<ImportResult> OpenAsync(string path, CancellationToken ct = default)
    {
        if (Directory.Exists(path))
            throw new InvalidDataException("Папки открывать нельзя.");
        var file = new FileInfo(path);
        if (!file.Exists)
            throw new FileNotFoundException("Файл не найден.", path);

        var title = NoteService.NormalizeTitle(file.Name);

        if (TextFiles.IsTextName(file.Name) && file.Length <= MaxTextBytes &&
            TextFiles.Decode(await ReadSharedAsync(path, ct)) is { } text)
        {
            var html = TextFiles.ToHtml(text);
            if (notes.FindIdentical(title, html) is { } existing)
                return new ImportResult(existing, "Такая заметка уже есть, она открыта");

            return new ImportResult(Create(title, html, text.Trim()), "Файл открыт как новая заметка");
        }

        if (ImageService.IsInlineImage(path))
        {
            var url = images.SaveFromFile(path);
            return new ImportResult(Create(title, $"<div><img src=\"{url}\"></div>", ""),
                "Картинка открыта как новая заметка");
        }

        var id = Create(title, "", "");
        try
        {
            await attachments.AddAsync(id, path, ct);
        }
        catch
        {
            notes.Delete(id); // пустую заметку после неудачи не оставляем
            throw;
        }

        return new ImportResult(id, "Файл прикреплён к новой заметке. Чтобы открыть его, щёлкните по нему внизу");
    }

    private long Create(string title, string html, string plainText)
    {
        var id = notes.Create().Id;
        notes.UpdateTitle(id, title);
        if (html.Length > 0) notes.UpdateContent(id, html, plainText);
        return id;
    }

    // Файл может быть открыт другой программой, например журнал, в который сейчас идёт запись.
    private static async Task<byte[]> ReadSharedAsync(string path, CancellationToken ct)
    {
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete);
        using var buffer = new MemoryStream();
        await stream.CopyToAsync(buffer, ct);
        return buffer.ToArray();
    }
}

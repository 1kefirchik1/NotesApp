namespace NotesApp.Ui.Editor;

/// <summary>Всё, что остальной код знает о редакторе. Реализация: встроенный редактор EditorView на WPF.</summary>
public interface IEditorHost
{
    event Action<long, string, string>? ContentChanged;      // id, html, текст
    event Action<string>? CommandRequested;                  // insertImage, draw, capture, attach
    event Action<long, IReadOnlyList<string>>? FilesReceived;
    event Action<long, byte[]>? ImageReceived;
    event Action<string>? LinkRequested;
    event Action<string>? Warning;
    event Action? Reloaded;

    Task InitializeAsync();
    Task LoadNoteAsync(long noteId, string html);
    Task UnloadAsync();

    /// <summary>Забирает изменения, которые редактор ещё не успел прислать сам.</summary>
    Task<EditorChange?> TakePendingAsync();

    Task SetEditableAsync(bool editable);
    Task InsertImageAsync(long noteId, string url);
    Task SetThemeAsync(bool dark);

    /// <summary>Текст открытой заметки без оформления, с сохранением пробелов и строк.</summary>
    Task<string> GetTextAsync();
    /// <summary>Печать заметки. Выбрав принтер «Microsoft Print to PDF», получаем PDF-файл.</summary>
    Task<bool> PrintAsync(string title, IReadOnlyList<string> attachmentLines);
    void Focus();
}

public sealed record EditorChange(long NoteId, string Html, string Text);

namespace NotesApp.Core.Models;

/// <summary>Строка списка заметок (без HTML, чтобы список загружался быстро).</summary>
/// <remarks>У заметки со скрытым содержимым Preview всегда пустой.</remarks>
public sealed record NoteSummary(
    long Id,
    string Title,
    string Preview,
    bool IsPinned,
    int AttachmentCount,
    DateTime UpdatedAtUtc,
    long? FolderId,
    bool IsHidden);

namespace NotesApp.Core.Models;

/// <summary>Заметка целиком. Content хранит HTML заметки, PlainText нужен для поиска и превью.</summary>
public sealed record Note(
    long Id,
    string Title,
    string Content,
    string PlainText,
    bool IsPinned,
    DateTime CreatedAtUtc,
    DateTime UpdatedAtUtc,
    long? FolderId = null,
    bool IsHidden = false);

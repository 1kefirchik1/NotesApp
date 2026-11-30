namespace NotesApp.Core.Models;

/// <summary>Вложение. StoredPath задаётся относительно папки files/.</summary>
public sealed record Attachment(
    long Id,
    long NoteId,
    string FileName,
    string StoredPath,
    long SizeBytes,
    bool IsPinned,
    DateTime AddedAtUtc);

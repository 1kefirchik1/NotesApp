using NotesApp.Core.Abstractions;
using NotesApp.Core.Models;
using NotesApp.Storage.Database;

namespace NotesApp.Storage.Repositories;

public sealed class AttachmentRepository(SqliteConnectionFactory factory) : IAttachmentRepository
{
    public IReadOnlyList<Attachment> ListForNote(long noteId)
    {
        using var connection = factory.Open();
        using var command = connection.Command(
            """
            SELECT id, note_id, file_name, stored_path, size_bytes, is_pinned, added_at
            FROM attachments WHERE note_id = $note
            ORDER BY is_pinned DESC, added_at, id;
            """,
            ("$note", noteId));
        using var reader = command.ExecuteReader();

        var result = new List<Attachment>();
        while (reader.Read())
        {
            result.Add(new Attachment(
                reader.GetInt64(0), reader.GetInt64(1), reader.GetString(2), reader.GetString(3),
                reader.GetInt64(4), reader.GetBoolean(5), reader.GetUtc(6)));
        }

        return result;
    }

    public Attachment Add(long noteId, string fileName, string storedPath, long sizeBytes)
    {
        var now = DateTime.UtcNow;
        using var connection = factory.Open();
        using var transaction = connection.BeginTransaction();

        long id;
        using (var command = connection.Command(
                   """
                   INSERT INTO attachments (note_id, file_name, stored_path, size_bytes, added_at)
                   VALUES ($note, $name, $path, $size, $now) RETURNING id;
                   """,
                   ("$note", noteId), ("$name", fileName), ("$path", storedPath),
                   ("$size", sizeBytes), ("$now", now.ToDb())))
        {
            id = Convert.ToInt64(command.ExecuteScalar());
        }

        Touch(connection, noteId, now);
        transaction.Commit();
        return new Attachment(id, noteId, fileName, storedPath, sizeBytes, false, now);
    }

    public void SetPinned(long attachmentId, bool pinned)
    {
        using var connection = factory.Open();
        connection.Execute("UPDATE attachments SET is_pinned = $pinned WHERE id = $id;",
            ("$id", attachmentId), ("$pinned", pinned));
    }

    public void Delete(Attachment attachment)
    {
        using var connection = factory.Open();
        using var transaction = connection.BeginTransaction();

        connection.Execute("INSERT OR IGNORE INTO cleanup_queue (kind, path) VALUES ($kind, $path);",
            ("$kind", (int)StoredFileKind.Attachment), ("$path", attachment.StoredPath));
        connection.Execute("DELETE FROM attachments WHERE id = $id;", ("$id", attachment.Id));
        Touch(connection, attachment.NoteId, DateTime.UtcNow);
        transaction.Commit();
    }

    private static void Touch(Microsoft.Data.Sqlite.SqliteConnection connection, long noteId, DateTime now) =>
        connection.Execute("UPDATE notes SET updated_at = $now WHERE id = $id;",
            ("$id", noteId), ("$now", now.ToDb()));
}

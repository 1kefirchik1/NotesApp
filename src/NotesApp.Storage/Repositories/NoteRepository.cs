using NotesApp.Core.Abstractions;
using NotesApp.Core.Models;
using NotesApp.Core.Services;
using NotesApp.Storage.Database;

namespace NotesApp.Storage.Repositories;

public sealed class NoteRepository(SqliteConnectionFactory factory) : INoteRepository
{
    public IReadOnlyList<NoteSummary> List(string? query, long? folderId)
    {
        const string sql = """
            SELECT n.id, n.title,
                   CASE WHEN n.is_hidden = 1 THEN '' ELSE substr(n.plain_text, 1, 200) END,
                   n.is_pinned,
                   (SELECT COUNT(*) FROM attachments a WHERE a.note_id = n.id),
                   n.updated_at, n.folder_id, n.is_hidden
            FROM notes n
            WHERE ($query = '' AND ($folder = -1
                                    OR ($folder = 0 AND n.folder_id IS NULL)
                                    OR n.folder_id = $folder))
               OR ($query <> '' AND (contains_ci(n.title, $query)
                    OR (n.is_hidden = 0 AND (contains_ci(n.plain_text, $query)
                        OR EXISTS (SELECT 1 FROM attachments a
                                   WHERE a.note_id = n.id AND contains_ci(a.file_name, $query))))))
            ORDER BY n.is_pinned DESC, n.updated_at DESC, n.id DESC;
            """;

        using var connection = factory.Open();
        using var command = connection.Command(sql, ("$query", query ?? ""), ("$folder", folderId ?? -1L));
        using var reader = command.ExecuteReader();

        var result = new List<NoteSummary>();
        while (reader.Read())
        {
            result.Add(new NoteSummary(
                reader.GetInt64(0), reader.GetString(1), reader.GetString(2),
                reader.GetBoolean(3), reader.GetInt32(4), reader.GetUtc(5),
                reader.IsDBNull(6) ? null : reader.GetInt64(6), reader.GetBoolean(7)));
        }

        return result;
    }

    public Note? Get(long id)
    {
        using var connection = factory.Open();
        using var command = connection.Command(
            "SELECT id, title, content, plain_text, is_pinned, created_at, updated_at, folder_id, is_hidden FROM notes WHERE id = $id;",
            ("$id", id));
        using var reader = command.ExecuteReader();

        return reader.Read()
            ? new Note(reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                reader.GetBoolean(4), reader.GetUtc(5), reader.GetUtc(6),
                reader.IsDBNull(7) ? null : reader.GetInt64(7), reader.GetBoolean(8))
            : null;
    }

    public Note Create(long? folderId)
    {
        var now = DateTime.UtcNow;
        using var connection = factory.Open();
        using var command = connection.Command(
            "INSERT INTO notes (created_at, updated_at, folder_id) VALUES ($now, $now, $folder) RETURNING id;",
            ("$now", now.ToDb()), ("$folder", folderId is { } f ? f : DBNull.Value));
        var id = Convert.ToInt64(command.ExecuteScalar());
        return new Note(id, "", "", "", false, now, now, folderId);
    }

    // Условие "<>" не даёт менять дату изменения, если содержимое осталось прежним.
    public void UpdateTitle(long id, string title)
    {
        using var connection = factory.Open();
        connection.Execute(
            "UPDATE notes SET title = $title, updated_at = $now WHERE id = $id AND title <> $title;",
            ("$id", id), ("$title", title), ("$now", DateTime.UtcNow.ToDb()));
    }

    public void UpdateContent(long id, string html, string plainText)
    {
        using var connection = factory.Open();
        connection.Execute(
            "UPDATE notes SET content = $html, plain_text = $text, updated_at = $now WHERE id = $id AND content <> $html;",
            ("$id", id), ("$html", html), ("$text", plainText), ("$now", DateTime.UtcNow.ToDb()));
    }

    public void SetPinned(long id, bool pinned)
    {
        using var connection = factory.Open();
        connection.Execute("UPDATE notes SET is_pinned = $pinned WHERE id = $id;",
            ("$id", id), ("$pinned", pinned));
    }

    public void SetFolder(long id, long? folderId)
    {
        using var connection = factory.Open();
        connection.Execute("UPDATE notes SET folder_id = $folder WHERE id = $id;",
            ("$id", id), ("$folder", folderId is { } f ? f : DBNull.Value));
    }

    public void SetHidden(long id, bool hidden)
    {
        using var connection = factory.Open();
        connection.Execute("UPDATE notes SET is_hidden = $hidden WHERE id = $id;",
            ("$id", id), ("$hidden", hidden));
    }

    public void Delete(long id, IEnumerable<(StoredFileKind Kind, string Path)> filesToRemove)
    {
        using var connection = factory.Open();
        using var transaction = connection.BeginTransaction();

        foreach (var (kind, path) in filesToRemove)
        {
            connection.Execute("INSERT OR IGNORE INTO cleanup_queue (kind, path) VALUES ($kind, $path);",
                ("$kind", (int)kind), ("$path", path));
        }

        connection.Execute("DELETE FROM notes WHERE id = $id;", ("$id", id));
        transaction.Commit();
    }

    public bool IsImageReferenced(string imageName)
    {
        using var connection = factory.Open();
        using var command = connection.Command(
            "SELECT EXISTS (SELECT 1 FROM notes WHERE instr(content, $url) > 0);",
            ("$url", ImageService.UrlPrefix + imageName));
        return Convert.ToInt64(command.ExecuteScalar()) != 0;
    }
}

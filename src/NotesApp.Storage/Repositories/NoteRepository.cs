using NotesApp.Core.Abstractions;
using NotesApp.Core.Models;
using NotesApp.Core.Services;
using NotesApp.Storage.Database;

namespace NotesApp.Storage.Repositories;

public sealed class NoteRepository(SqliteConnectionFactory factory) : INoteRepository
{
    public IReadOnlyList<NoteSummary> List(string? query)
    {
        const string sql = """
            SELECT n.id, n.title, substr(n.plain_text, 1, 200), n.is_pinned,
                   (SELECT COUNT(*) FROM attachments a WHERE a.note_id = n.id),
                   n.updated_at
            FROM notes n
            WHERE $query = ''
               OR contains_ci(n.title, $query)
               OR contains_ci(n.plain_text, $query)
               OR EXISTS (SELECT 1 FROM attachments a
                          WHERE a.note_id = n.id AND contains_ci(a.file_name, $query))
            ORDER BY n.is_pinned DESC, n.updated_at DESC, n.id DESC;
            """;

        using var connection = factory.Open();
        using var command = connection.Command(sql, ("$query", query ?? ""));
        using var reader = command.ExecuteReader();

        var result = new List<NoteSummary>();
        while (reader.Read())
        {
            result.Add(new NoteSummary(
                reader.GetInt64(0), reader.GetString(1), reader.GetString(2),
                reader.GetBoolean(3), reader.GetInt32(4), reader.GetUtc(5)));
        }

        return result;
    }

    public Note? Get(long id)
    {
        using var connection = factory.Open();
        using var command = connection.Command(
            "SELECT id, title, content, plain_text, is_pinned, created_at, updated_at FROM notes WHERE id = $id;",
            ("$id", id));
        using var reader = command.ExecuteReader();

        return reader.Read()
            ? new Note(reader.GetInt64(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                reader.GetBoolean(4), reader.GetUtc(5), reader.GetUtc(6))
            : null;
    }

    public Note Create()
    {
        var now = DateTime.UtcNow;
        using var connection = factory.Open();
        using var command = connection.Command(
            "INSERT INTO notes (created_at, updated_at) VALUES ($now, $now) RETURNING id;",
            ("$now", now.ToDb()));
        var id = Convert.ToInt64(command.ExecuteScalar());
        return new Note(id, "", "", "", false, now, now);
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

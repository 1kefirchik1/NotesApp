using NotesApp.Core.Abstractions;
using NotesApp.Core.Models;
using NotesApp.Storage.Database;

namespace NotesApp.Storage.Repositories;

public sealed class CleanupQueue(SqliteConnectionFactory factory) : ICleanupQueue
{
    public IReadOnlyList<(StoredFileKind Kind, string Path)> Pending()
    {
        using var connection = factory.Open();
        using var command = connection.Command("SELECT kind, path FROM cleanup_queue;");
        using var reader = command.ExecuteReader();

        var result = new List<(StoredFileKind, string)>();
        while (reader.Read()) result.Add(((StoredFileKind)reader.GetInt32(0), reader.GetString(1)));
        return result;
    }

    public void Remove(StoredFileKind kind, string path)
    {
        using var connection = factory.Open();
        connection.Execute("DELETE FROM cleanup_queue WHERE kind = $kind AND path = $path;",
            ("$kind", (int)kind), ("$path", path));
    }
}

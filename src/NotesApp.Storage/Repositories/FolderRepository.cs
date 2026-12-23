using Microsoft.Data.Sqlite;
using NotesApp.Core.Abstractions;
using NotesApp.Core.Models;
using NotesApp.Storage.Database;

namespace NotesApp.Storage.Repositories;

public sealed class FolderRepository(SqliteConnectionFactory factory) : IFolderRepository
{
    private const int ConstraintError = 19;

    public IReadOnlyList<Folder> List()
    {
        using var connection = factory.Open();
        using var command = connection.Command(
            """
            SELECT f.id, f.name, (SELECT COUNT(*) FROM notes n WHERE n.folder_id = f.id)
            FROM folders f ORDER BY f.name COLLATE NOCASE, f.id;
            """);
        using var reader = command.ExecuteReader();

        var result = new List<Folder>();
        while (reader.Read()) result.Add(new Folder(reader.GetInt64(0), reader.GetString(1), reader.GetInt32(2)));
        return result;
    }

    public Folder Create(string name)
    {
        try
        {
            using var connection = factory.Open();
            using var command = connection.Command(
                "INSERT INTO folders (name) VALUES ($name) RETURNING id;", ("$name", name));
            return new Folder(Convert.ToInt64(command.ExecuteScalar()), name, 0);
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == ConstraintError)
        {
            throw new InvalidOperationException("Папка с таким названием уже есть.");
        }
    }

    public void Rename(long id, string name)
    {
        try
        {
            using var connection = factory.Open();
            connection.Execute("UPDATE folders SET name = $name WHERE id = $id;", ("$id", id), ("$name", name));
        }
        catch (SqliteException ex) when (ex.SqliteErrorCode == ConstraintError)
        {
            throw new InvalidOperationException("Папка с таким названием уже есть.");
        }
    }

    public void Delete(long id)
    {
        using var connection = factory.Open();
        using var transaction = connection.BeginTransaction();
        // Не рассчитываем на каскады базы: заметки явно выводятся из папки.
        connection.Execute("UPDATE notes SET folder_id = NULL WHERE folder_id = $id;", ("$id", id));
        connection.Execute("DELETE FROM folders WHERE id = $id;", ("$id", id));
        transaction.Commit();
    }
}

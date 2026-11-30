using Microsoft.Data.Sqlite;

namespace NotesApp.Storage.Database;

public sealed class SqliteConnectionFactory(AppPaths paths)
{
    private readonly string _connectionString = new SqliteConnectionStringBuilder
    {
        DataSource = paths.Database,
        ForeignKeys = true,
        DefaultTimeout = 10
    }.ToString();

    public SqliteConnection Open()
    {
        var connection = new SqliteConnection(_connectionString);
        connection.Open();
        // Встроенный LIKE в SQLite не умеет сравнивать кириллицу без учёта регистра.
        connection.CreateFunction<string, string, bool>("contains_ci",
            (text, query) => Fold(text).Contains(Fold(query), StringComparison.OrdinalIgnoreCase),
            isDeterministic: true);
        return connection;
    }

    private static string Fold(string value) => value.Replace('ё', 'е').Replace('Ё', 'Е');
}

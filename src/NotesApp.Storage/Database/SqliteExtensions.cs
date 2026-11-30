using System.Globalization;
using Microsoft.Data.Sqlite;

namespace NotesApp.Storage.Database;

internal static class SqliteExtensions
{
    public static SqliteCommand Command(this SqliteConnection connection, string sql,
        params (string Name, object Value)[] parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in parameters) command.Parameters.AddWithValue(name, value);
        return command;
    }

    public static int Execute(this SqliteConnection connection, string sql,
        params (string Name, object Value)[] parameters)
    {
        using var command = connection.Command(sql, parameters);
        return command.ExecuteNonQuery();
    }

    public static string ToDb(this DateTime utc) => utc.ToString("O", CultureInfo.InvariantCulture);

    public static DateTime GetUtc(this SqliteDataReader reader, int ordinal) =>
        DateTime.Parse(reader.GetString(ordinal), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
}

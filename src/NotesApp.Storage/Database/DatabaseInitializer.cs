namespace NotesApp.Storage.Database;

public sealed class DatabaseInitializer(SqliteConnectionFactory factory)
{
    private const int SchemaVersion = 1;

    private const string Schema = """
        CREATE TABLE IF NOT EXISTS notes (
            id         INTEGER PRIMARY KEY AUTOINCREMENT,
            title      TEXT    NOT NULL DEFAULT '',
            content    TEXT    NOT NULL DEFAULT '',
            plain_text TEXT    NOT NULL DEFAULT '',
            is_pinned  INTEGER NOT NULL DEFAULT 0,
            created_at TEXT    NOT NULL,
            updated_at TEXT    NOT NULL
        );
        CREATE TABLE IF NOT EXISTS attachments (
            id          INTEGER PRIMARY KEY AUTOINCREMENT,
            note_id     INTEGER NOT NULL REFERENCES notes(id) ON DELETE CASCADE,
            file_name   TEXT    NOT NULL,
            stored_path TEXT    NOT NULL UNIQUE,
            size_bytes  INTEGER NOT NULL,
            is_pinned   INTEGER NOT NULL DEFAULT 0,
            added_at    TEXT    NOT NULL
        );
        CREATE INDEX IF NOT EXISTS ix_attachments_note ON attachments(note_id);
        CREATE INDEX IF NOT EXISTS ix_notes_order ON notes(is_pinned DESC, updated_at DESC);
        CREATE TABLE IF NOT EXISTS cleanup_queue (
            kind INTEGER NOT NULL,
            path TEXT    NOT NULL,
            PRIMARY KEY (kind, path)
        );
        """;

    public void Initialize()
    {
        using var connection = factory.Open();

        using (var versionCommand = connection.Command("PRAGMA user_version;"))
        {
            var version = Convert.ToInt32(versionCommand.ExecuteScalar());
            if (version > SchemaVersion)
                throw new InvalidOperationException(
                    "База создана более новой версией приложения. Установите свежую версию.");
        }

        connection.Execute("PRAGMA journal_mode = WAL;");
        using var transaction = connection.BeginTransaction();
        connection.Execute(Schema);
        connection.Execute($"PRAGMA user_version = {SchemaVersion};");
        transaction.Commit();
    }
}

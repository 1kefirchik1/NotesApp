namespace NotesApp.Storage.Database;

public sealed class DatabaseInitializer(SqliteConnectionFactory factory)
{
    private const int SchemaVersion = 3;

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

    // Версия 3: папки и скрытое содержимое. Строки DROP убирают следы синхронизации из версии 1.2,
    // если база уже была обновлена ею.
    private const string FolderSchema = """
        DROP TRIGGER IF EXISTS tr_note_added;
        DROP TRIGGER IF EXISTS tr_note_changed;
        DROP TRIGGER IF EXISTS tr_note_removed;
        DROP TRIGGER IF EXISTS tr_file_added;
        DROP TRIGGER IF EXISTS tr_file_changed;
        DROP TRIGGER IF EXISTS tr_file_removed;
        DROP INDEX IF EXISTS ix_notes_sync;
        DROP TABLE IF EXISTS tombstones;
        DROP TABLE IF EXISTS sync_state;

        CREATE TABLE IF NOT EXISTS folders (
            id   INTEGER PRIMARY KEY AUTOINCREMENT,
            name TEXT NOT NULL COLLATE NOCASE UNIQUE
        );
        ALTER TABLE notes ADD COLUMN folder_id INTEGER REFERENCES folders(id) ON DELETE SET NULL;
        ALTER TABLE notes ADD COLUMN is_hidden INTEGER NOT NULL DEFAULT 0;
        CREATE INDEX IF NOT EXISTS ix_notes_folder ON notes(folder_id);
        """;

    public void Initialize()
    {
        using var connection = factory.Open();

        int version;
        using (var versionCommand = connection.Command("PRAGMA user_version;"))
        {
            version = Convert.ToInt32(versionCommand.ExecuteScalar());
            if (version > SchemaVersion)
                throw new InvalidOperationException(
                    "База создана более новой версией приложения. Установите свежую версию.");
        }

        connection.Execute("PRAGMA journal_mode = WAL;");
        using var transaction = connection.BeginTransaction();
        connection.Execute(Schema);
        if (version < 3) connection.Execute(FolderSchema);
        connection.Execute($"PRAGMA user_version = {SchemaVersion};");
        transaction.Commit();
    }
}

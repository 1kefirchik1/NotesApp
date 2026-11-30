namespace NotesApp.Storage;

/// <summary>Все пути к данным пользователя: %APPDATA%\NotesApp\.</summary>
public sealed class AppPaths
{
    public AppPaths(string? root = null)
    {
        Root = root ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "NotesApp");
    }

    public string Root { get; }
    public string Database => Path.Combine(Root, "notes.db");
    public string Images => Path.Combine(Root, "images");
    public string Files => Path.Combine(Root, "files");
    public string Logs => Path.Combine(Root, "logs");
    public string Settings => Path.Combine(Root, "settings.json");

    public void EnsureCreated()
    {
        Directory.CreateDirectory(Root);
        Directory.CreateDirectory(Images);
        Directory.CreateDirectory(Files);
        Directory.CreateDirectory(Logs);
    }
}

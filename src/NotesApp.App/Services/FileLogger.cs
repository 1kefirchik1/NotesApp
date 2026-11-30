using System.IO;

namespace NotesApp.Ui.Services;

public sealed class FileLogger(string folder)
{
    private readonly object _sync = new();

    public void Error(string message, Exception exception)
    {
        try
        {
            lock (_sync)
            {
                var path = Path.Combine(folder, $"{DateTime.Now:yyyy-MM}.log");
                File.AppendAllText(path,
                    $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {message}{Environment.NewLine}{exception}{Environment.NewLine}");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Журнал не должен ронять приложение.
        }
    }
}

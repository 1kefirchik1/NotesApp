using System.Text.Json;
using NotesApp.Core.Abstractions;
using NotesApp.Core.Models;

namespace NotesApp.Storage.Files;

public sealed class JsonSettingsStore(AppPaths paths) : ISettingsStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(paths.Settings))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(paths.Settings), Options) ?? new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Повреждённые настройки не должны мешать запуску: берём значения по умолчанию.
        }

        return new AppSettings();
    }

    public void Save(AppSettings settings)
    {
        var temp = paths.Settings + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(settings, Options));
        File.Move(temp, paths.Settings, overwrite: true);
    }
}

using NotesApp.Core.Models;

namespace NotesApp.Core.Abstractions;

public interface ISettingsStore
{
    AppSettings Load();
    void Save(AppSettings settings);
}

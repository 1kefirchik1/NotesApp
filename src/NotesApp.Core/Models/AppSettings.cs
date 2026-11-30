namespace NotesApp.Core.Models;

public sealed class AppSettings
{
    public bool DarkTheme { get; set; }
    public double WindowWidth { get; set; } = 1100;
    public double WindowHeight { get; set; } = 720;
    public bool Maximized { get; set; }
    public long? LastNoteId { get; set; }
}

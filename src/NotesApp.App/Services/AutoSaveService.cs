using System.Windows.Threading;
using NotesApp.Core.Services;

namespace NotesApp.Ui.Services;

/// <summary>Копит изменения и записывает их с небольшой задержкой. При ошибке повторяет попытку.</summary>
public sealed class AutoSaveService
{
    private sealed class Pending
    {
        public string? Title;
        public (string Html, string Text)? Content;
    }

    private readonly NoteService _notes;
    private readonly FileLogger _logger;
    private readonly Dictionary<long, Pending> _pending = [];
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(500) };

    public AutoSaveService(NoteService notes, FileLogger logger)
    {
        _notes = notes;
        _logger = logger;
        _timer.Tick += (_, _) => Flush();
    }

    public event Action<long>? Saved;
    public event Action<string>? Failed;

    public void SetTitle(long noteId, string title)
    {
        Get(noteId).Title = title;
        Restart();
    }

    public void SetContent(long noteId, string html, string text)
    {
        Get(noteId).Content = (html, text);
        Restart();
    }

    public void Discard(long noteId) => _pending.Remove(noteId);

    /// <summary>true, если все изменения записаны.</summary>
    public bool Flush()
    {
        _timer.Stop();
        foreach (var (id, change) in _pending.ToArray())
        {
            try
            {
                if (change.Title is not null) _notes.UpdateTitle(id, change.Title);
                if (change.Content is { } content) _notes.UpdateContent(id, content.Html, content.Text);
                _pending.Remove(id);
                Saved?.Invoke(id);
            }
            catch (Exception ex)
            {
                _logger.Error($"Не удалось сохранить заметку {id}", ex);
                Failed?.Invoke(ex.Message);
            }
        }

        if (_pending.Count > 0) _timer.Start();
        return _pending.Count == 0;
    }

    private Pending Get(long noteId)
    {
        if (!_pending.TryGetValue(noteId, out var pending)) _pending[noteId] = pending = new Pending();
        return pending;
    }

    private void Restart()
    {
        _timer.Stop();
        _timer.Start();
    }
}

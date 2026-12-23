using CommunityToolkit.Mvvm.ComponentModel;
using NotesApp.Core.Models;

namespace NotesApp.Ui.ViewModels;

public sealed class NoteListItemViewModel : ObservableObject
{
    private string _title = "";
    private string _preview = "";
    private bool _isPinned;
    private int _attachmentCount;
    private DateTime _updatedAtUtc;

    public NoteListItemViewModel(NoteSummary note)
    {
        Id = note.Id;
        Title = note.Title;
        Preview = note.Preview;
        IsPinned = note.IsPinned;
        AttachmentCount = note.AttachmentCount;
        UpdatedAtUtc = note.UpdatedAtUtc;
        FolderId = note.FolderId;
        _isHidden = note.IsHidden;
    }

    private bool _isHidden;

    public long? FolderId { get; set; }

    public bool IsHidden
    {
        get => _isHidden;
        set
        {
            if (!SetProperty(ref _isHidden, value)) return;
            OnPropertyChanged(nameof(PreviewText));
            OnPropertyChanged(nameof(HideMenuText));
        }
    }

    public string HideMenuText => IsHidden ? "Показывать содержимое" : "Скрыть содержимое";

    /// <summary>Что показывать в списке: у скрытой заметки текста нет, пока её не откроют.</summary>
    public string PreviewText => IsHidden ? "🔒 Содержимое скрыто" : _preview;

    public long Id { get; }

    public string Title
    {
        get => _title;
        set => SetProperty(ref _title, string.IsNullOrWhiteSpace(value) ? "Без названия" : value);
    }

    public string Preview
    {
        get => _preview;
        set
        {
            var text = value.Length > 200 ? value[..200] : value;
            var line = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            SetProperty(ref _preview, line.Length == 0 ? "Нет текста" : line);
            OnPropertyChanged(nameof(PreviewText));
        }
    }

    public bool IsPinned
    {
        get => _isPinned;
        set
        {
            if (SetProperty(ref _isPinned, value)) OnPropertyChanged(nameof(PinMenuText));
        }
    }

    public string PinMenuText => IsPinned ? "Открепить" : "Закрепить";

    public int AttachmentCount
    {
        get => _attachmentCount;
        set
        {
            if (SetProperty(ref _attachmentCount, value)) OnPropertyChanged(nameof(AttachmentText));
        }
    }

    public string AttachmentText => AttachmentCount == 0 ? "" : $"📎 {AttachmentCount}";

    public DateTime UpdatedAtUtc
    {
        get => _updatedAtUtc;
        set
        {
            if (SetProperty(ref _updatedAtUtc, value)) OnPropertyChanged(nameof(DateText));
        }
    }

    public string DateText
    {
        get
        {
            var local = UpdatedAtUtc.ToLocalTime();
            return local.Date == DateTime.Today ? local.ToString("HH:mm") : local.ToString("dd.MM.yyyy");
        }
    }
}

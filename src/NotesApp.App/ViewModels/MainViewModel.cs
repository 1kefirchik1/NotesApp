using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NotesApp.Core.Models;
using NotesApp.Core.Services;
using NotesApp.Ui.Editor;
using NotesApp.Ui.Services;
using NotesApp.Ui.Views;

namespace NotesApp.Ui.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private const string ImageFilter = "Картинки|*.png;*.jpg;*.jpeg;*.gif;*.webp;*.bmp|Все файлы|*.*";

    private readonly NoteService _notes;
    private readonly FolderService _folders;
    private readonly AttachmentService _attachments;
    private readonly ImageService _images;
    private readonly FileImportService _import;
    private readonly HtmlExportService _export;
    private readonly IEditorHost _editor;
    private readonly DialogService _dialogs;
    private readonly AutoSaveService _autoSave;
    private readonly ThemeService _themes;
    private readonly ScreenCaptureService _capture;
    private readonly FileIconProvider _icons;
    private readonly FileLauncher _launcher;
    private readonly AppSettings _settings;
    private readonly FileLogger _logger;
    private readonly SemaphoreSlim _switchGate = new(1, 1);
    private readonly Queue<string> _openQueue = new();

    private NoteListItemViewModel? _selectedNote;
    private string _searchText = "";
    private string _title = "";
    private string _status = "";
    private long? _currentId;
    private bool _currentPinned;
    private bool _isReady;
    private bool _openingFiles;
    private int _busy;

    public MainViewModel(NoteService notes, FolderService folders, AttachmentService attachments, ImageService images,
        FileImportService import, HtmlExportService export, IEditorHost editor, DialogService dialogs, AutoSaveService autoSave,
        ThemeService themes, ScreenCaptureService capture, FileIconProvider icons, FileLauncher launcher,
        AppSettings settings, FileLogger logger)
    {
        _notes = notes;
        _folders = folders;
        _attachments = attachments;
        _images = images;
        _import = import;
        _export = export;
        _editor = editor;
        _dialogs = dialogs;
        _autoSave = autoSave;
        _themes = themes;
        _capture = capture;
        _icons = icons;
        _launcher = launcher;
        _settings = settings;
        _logger = logger;

        NewNoteCommand = new AsyncRelayCommand(() => RunAsync(NewNoteAsync));
        DeleteNoteCommand = new AsyncRelayCommand<NoteListItemViewModel?>(item => RunAsync(() => DeleteNoteAsync(item)));
        TogglePinCommand = new AsyncRelayCommand<NoteListItemViewModel?>(item => RunAsync(() => TogglePinAsync(item)));
        OpenFileCommand = new AsyncRelayCommand(() => RunAsync(PickAndOpenAsync));
        ToggleThemeCommand = new AsyncRelayCommand(() => RunAsync(ToggleThemeAsync));
        NewFolderCommand = new RelayCommand(() => Run(NewFolder));
        RenameFolderCommand = new RelayCommand(() => Run(RenameFolder));
        DeleteFolderCommand = new RelayCommand(() => Run(DeleteFolder));
        ToggleHiddenCommand = new AsyncRelayCommand<NoteListItemViewModel?>(item => RunAsync(() => ToggleHiddenAsync(item)));
        ExportCommand = new AsyncRelayCommand(() => RunAsync(ExportAsync));
        AttachCommand = new AsyncRelayCommand(() => RunAsync(PickAttachmentsAsync));
        OpenAttachmentCommand = new RelayCommand<AttachmentViewModel>(a => Run(() => OpenAttachment(a!)));
        SaveAttachmentCommand = new AsyncRelayCommand<AttachmentViewModel>(a => RunAsync(() => SaveAttachmentAsync(a!)));
        PinAttachmentCommand = new RelayCommand<AttachmentViewModel>(a => Run(() => PinAttachment(a!)));
        RemoveAttachmentCommand = new RelayCommand<AttachmentViewModel>(a => Run(() => RemoveAttachments([a!])));
        RemoveSelectedAttachmentsCommand = new RelayCommand<System.Collections.IList>(list => Run(() =>
            RemoveAttachments(list?.OfType<AttachmentViewModel>().ToList() ?? [])));

        _editor.ContentChanged += _autoSave.SetContent;
        _editor.CommandRequested += name => _ = RunAsync(() => OnEditorCommandAsync(name));
        _editor.FilesReceived += (id, paths) => _ = RunAsync(() => AddFilesAsync(id, paths, inlineImages: true));
        _editor.ImageReceived += (id, data) => _ = RunAsync(() => InsertImageAsync(id, data));
        _editor.LinkRequested += url => Run(() => _launcher.OpenLink(url));
        _editor.Warning += message => _dialogs.Error(message);
        _editor.Reloaded += () => _ = RunAsync(ReloadEditorAsync);
        _autoSave.Saved += OnSaved;
        _autoSave.Failed += message => Status = "Не удалось сохранить: " + message;
    }

    public ObservableCollection<NoteListItemViewModel> Notes { get; } = [];
    public ObservableCollection<AttachmentViewModel> Attachments { get; } = [];

    /// <summary>Фильтр списка: «Все заметки», «Без папки» и папки.</summary>
    public ObservableCollection<FolderChoice> FolderFilters { get; } = [];

    /// <summary>Куда можно переложить заметку: «Без папки» и папки.</summary>
    public ObservableCollection<FolderChoice> FolderTargets { get; } = [];

    private FolderChoice? _selectedFilter;
    private FolderChoice? _currentFolder;
    private bool _currentHidden;
    private bool _syncingFolders;

    public FolderChoice? SelectedFilter
    {
        get => _selectedFilter;
        set
        {
            if (!SetProperty(ref _selectedFilter, value) || _syncingFolders) return;
            OnPropertyChanged(nameof(IsRealFolderSelected));
            Run(RefreshList);
        }
    }

    /// <summary>Переименовать и удалить можно только настоящую папку, не «Все» и не «Без папки».</summary>
    public bool IsRealFolderSelected => _selectedFilter?.Id is > 0;

    public FolderChoice? CurrentFolder
    {
        get => _currentFolder;
        set
        {
            if (!SetProperty(ref _currentFolder, value) || _syncingFolders) return;
            if (_currentId is { } id && value is not null) Run(() => MoveCurrentNote(id, value));
        }
    }

    public string HideButtonText => _currentHidden ? "Не скрывать" : "Скрыть содержимое";

    public IAsyncRelayCommand NewNoteCommand { get; }
    public IAsyncRelayCommand<NoteListItemViewModel?> DeleteNoteCommand { get; }
    public IAsyncRelayCommand<NoteListItemViewModel?> TogglePinCommand { get; }
    public IAsyncRelayCommand OpenFileCommand { get; }
    public IAsyncRelayCommand ToggleThemeCommand { get; }
    public IRelayCommand NewFolderCommand { get; }
    public IRelayCommand RenameFolderCommand { get; }
    public IRelayCommand DeleteFolderCommand { get; }
    public IAsyncRelayCommand<NoteListItemViewModel?> ToggleHiddenCommand { get; }
    public IAsyncRelayCommand ExportCommand { get; }
    public IAsyncRelayCommand AttachCommand { get; }
    public IRelayCommand<AttachmentViewModel> OpenAttachmentCommand { get; }
    public IAsyncRelayCommand<AttachmentViewModel> SaveAttachmentCommand { get; }
    public IRelayCommand<AttachmentViewModel> PinAttachmentCommand { get; }
    public IRelayCommand<AttachmentViewModel> RemoveAttachmentCommand { get; }
    public IRelayCommand<System.Collections.IList> RemoveSelectedAttachmentsCommand { get; }

    public NoteListItemViewModel? SelectedNote
    {
        get => _selectedNote;
        set
        {
            // null приходит, когда список перестраивается: открытую заметку при этом не закрываем.
            if (SetProperty(ref _selectedNote, value) && value is not null && value.Id != _currentId)
                _ = RunAsync(() => OpenNoteAsync(value.Id));
        }
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value)) Run(RefreshList);
        }
    }

    public string Title
    {
        get => _title;
        set
        {
            if (SetProperty(ref _title, value) && _currentId is { } id) _autoSave.SetTitle(id, value);
        }
    }

    public string Status
    {
        get => _status;
        private set => SetProperty(ref _status, value);
    }

    public bool HasNote => _currentId is not null;

    /// <summary>Пока заметка не выбрана, вместо редактора показывается подсказка.</summary>
    public bool IsEditorVisible => !_isReady || HasNote;

    public bool IsBusy => _busy > 0;
    public string PinButtonText => _currentPinned ? "Открепить" : "Закрепить";
    public string AttachmentsHeader => $"Вложения ({Attachments.Count})";
    public NoteListItemViewModel? CurrentItem => Notes.FirstOrDefault(n => n.Id == _currentId);

    public async Task StartAsync()
    {
        await _editor.InitializeAsync();
        ReloadFolders();
        await _editor.SetThemeAsync(_themes.IsDark);
        _isReady = true;
        RefreshList();
        var first = Notes.FirstOrDefault(n => n.Id == _settings.LastNoteId) ?? Notes.FirstOrDefault();
        if (first is not null) SelectedNote = first;
        else await _editor.UnloadAsync();
        RaiseNoteState();
        _ = RunAsync(ProcessOpenQueueAsync);
    }

    /// <summary>Открывает файлы как заметки. До запуска редактора они ждут в очереди.</summary>
    public Task OpenFilesAsync(IReadOnlyList<string> paths)
    {
        foreach (var path in paths) _openQueue.Enqueue(path);
        return RunAsync(ProcessOpenQueueAsync);
    }

    public void SaveNow() => _autoSave.Flush();

    /// <summary>true, если окно можно закрывать.</summary>
    public async Task<bool> PrepareCloseAsync()
    {
        if (IsBusy)
        {
            _dialogs.Info("Файлы ещё копируются. Дождитесь окончания и закройте приложение снова.");
            return false;
        }

        try
        {
            await CollectPendingAsync();
        }
        catch (Exception ex)
        {
            _logger.Error("Не удалось получить изменения из редактора при закрытии", ex);
        }

        _settings.LastNoteId = _currentId;
        return _autoSave.Flush() ||
               _dialogs.Confirm("Часть изменений не удалось сохранить. Закрыть и потерять их?");
    }

    public Task AttachDroppedAsync(IReadOnlyList<string> paths) => RunAsync(async () =>
    {
        if (_currentId is { } id) await AddFilesAsync(id, paths, inlineImages: false);
        else _dialogs.Info("Сначала создайте или выберите заметку.");
    });

    private async Task PickAndOpenAsync()
    {
        var text = string.Join(";", TextFiles.Extensions.Select(x => "*" + x));
        var files = _dialogs.PickFiles("Открыть файл", $"Все файлы|*.*|Текстовые файлы|{text}");
        if (files.Count > 0) await OpenFilesAsync(files);
    }

    private async Task ProcessOpenQueueAsync()
    {
        if (!_isReady || _openingFiles) return;
        _openingFiles = true;
        var errors = new List<string>();
        try
        {
            while (_openQueue.Count > 0)
            {
                await WaitForDialogsAsync();
                var path = _openQueue.Dequeue();
                try
                {
                    await OpenFileAsync(path);
                }
                catch (Exception ex)
                {
                    _logger.Error($"Не удалось открыть файл {path}", ex);
                    errors.Add($"{Path.GetFileName(path)}: {ex.Message}");
                }
            }
        }
        finally
        {
            _openingFiles = false;
        }

        if (errors.Count > 0) _dialogs.Error("Не удалось открыть:\n" + string.Join("\n", errors.Take(10)));
    }

    private async Task OpenFileAsync(string path)
    {
        SetBusy(+1);
        try
        {
            Status = $"Открываю «{Path.GetFileName(path)}»…";
            var result = await _import.OpenAsync(path);
            await WaitForDialogsAsync(); // пока копировался файл, пользователь мог открыть диалог

            await _switchGate.WaitAsync();
            try
            {
                await FlushAsync();
                _searchText = "";
                OnPropertyChanged(nameof(SearchText));
                RefreshList();
                await ShowNoteAsync(result.NoteId);
                _selectedNote = CurrentItem;
                OnPropertyChanged(nameof(SelectedNote));
                Status = result.Message;
            }
            finally
            {
                _switchGate.Release();
            }
        }
        finally
        {
            SetBusy(-1);
        }
    }

    private async Task WaitForDialogsAsync()
    {
        while (_dialogs.IsBlocking) await Task.Delay(300);
    }

    private async Task CollectPendingAsync()
    {
        if (!_isReady) return;
        if (await _editor.TakePendingAsync() is { } change)
            _autoSave.SetContent(change.NoteId, change.Html, change.Text);
    }

    private async Task FlushAsync()
    {
        await CollectPendingAsync();
        _autoSave.Flush();
    }

    private void RefreshList()
    {
        if (!_isReady) return;
        _autoSave.Flush();
        var items = _notes.List(SearchText, _selectedFilter?.Id).Select(n => new NoteListItemViewModel(n)).ToList();
        Notes.Clear();
        foreach (var item in items) Notes.Add(item);

        _selectedNote = CurrentItem;
        OnPropertyChanged(nameof(SelectedNote));
    }

    private async Task OpenNoteAsync(long id)
    {
        await _switchGate.WaitAsync();
        try
        {
            // Пока ждали очереди, пользователь мог выбрать другую заметку.
            if (SelectedNote?.Id != id || _currentId == id) return;
            await FlushAsync();
            await ShowNoteAsync(id);
        }
        finally
        {
            _switchGate.Release();
        }
    }

    private async Task ShowNoteAsync(long id)
    {
        var note = _notes.Get(id);
        if (note is null)
        {
            await CloseNoteAsync();
            RefreshList();
            return;
        }

        _currentId = null; // чтобы установка Title не считалась правкой пользователя
        Title = note.Title;
        _currentId = note.Id;
        _currentPinned = note.IsPinned;
        _currentHidden = note.IsHidden;
        SelectCurrentFolder(note.FolderId);
        LoadAttachments(note.Id);
        RaiseNoteState();
        await _editor.LoadNoteAsync(note.Id, note.Content);
        Status = $"Изменено {note.UpdatedAtUtc.ToLocalTime():dd.MM.yyyy HH:mm}";
    }

    private async Task CloseNoteAsync()
    {
        _currentId = null;
        _currentPinned = false;
        _currentHidden = false;
        Title = "";
        Attachments.Clear();
        Status = "";
        RaiseNoteState();
        await _editor.UnloadAsync();
    }

    private async Task ReloadEditorAsync()
    {
        _autoSave.Flush();
        await _editor.SetThemeAsync(_themes.IsDark);
        if (_currentId is { } id) await ShowNoteAsync(id);
    }

    private async Task NewNoteAsync()
    {
        if (!_isReady) return;
        long id;
        await _switchGate.WaitAsync();
        try
        {
            await FlushAsync();
            _searchText = "";
            OnPropertyChanged(nameof(SearchText));
            id = _notes.Create(_selectedFilter?.Id).Id;
            RefreshList();
            await ShowNoteAsync(id);
            _selectedNote = CurrentItem;
            OnPropertyChanged(nameof(SelectedNote));
        }
        finally
        {
            _switchGate.Release();
        }

        _editor.Focus();
    }

    private async Task DeleteNoteAsync(NoteListItemViewModel? item)
    {
        item ??= CurrentItem ?? SelectedNote;
        var id = item?.Id ?? _currentId;
        if (id is null) return;
        var name = item?.Title ?? Title;
        if (!_dialogs.Confirm($"Удалить заметку «{name}» вместе с вложениями? Это нельзя отменить.")) return;

        await _switchGate.WaitAsync();
        try
        {
            await FlushAsync();
            var index = item is null ? 0 : Math.Max(0, Notes.IndexOf(item));
            var wasCurrent = id == _currentId;
            if (wasCurrent) await CloseNoteAsync();
            _autoSave.Discard(id.Value);
            _notes.Delete(id.Value);
            RefreshList();

            if (wasCurrent && Notes.Count > 0)
            {
                var next = Notes[Math.Min(index, Notes.Count - 1)];
                await ShowNoteAsync(next.Id);
                _selectedNote = next;
                OnPropertyChanged(nameof(SelectedNote));
            }
        }
        finally
        {
            _switchGate.Release();
        }
    }

    private async Task TogglePinAsync(NoteListItemViewModel? item)
    {
        var id = item?.Id ?? _currentId;
        if (id is null) return;
        await FlushAsync();
        var note = _notes.Get(id.Value);
        if (note is null) return;

        _notes.SetPinned(note.Id, !note.IsPinned);
        if (note.Id == _currentId) _currentPinned = !note.IsPinned;
        RefreshList();
        OnPropertyChanged(nameof(PinButtonText));
    }

    private async Task ToggleThemeAsync()
    {
        _themes.Apply(!_themes.IsDark);
        _settings.DarkTheme = _themes.IsDark;
        await _editor.SetThemeAsync(_themes.IsDark);
    }

    private async Task OnEditorCommandAsync(string name)
    {
        if (_currentId is not { } id) return;
        switch (name)
        {
            case "insertImage":
                var files = _dialogs.PickFiles("Вставить картинку", ImageFilter);
                if (files.Count > 0) await AddFilesAsync(id, files, inlineImages: true);
                break;
            case "attach":
                await PickAttachmentsAsync();
                break;
            case "draw":
                var drawing = new DrawingWindow { Owner = _dialogs.Owner };
                _themes.ApplyTitleBar(drawing);
                if (drawing.ShowDialog() == true && drawing.Result is { } picture)
                    await InsertImageAsync(id, picture);
                break;
            case "capture":
                if (await _capture.CaptureRegionAsync(_dialogs.Owner) is { } shot)
                    await InsertImageAsync(id, shot);
                break;
        }
    }

    private async Task InsertImageAsync(long noteId, byte[] data)
    {
        if (noteId != _currentId) return;
        var url = _images.Save(data);
        await _editor.InsertImageAsync(noteId, url);
    }

    private async Task PickAttachmentsAsync()
    {
        if (_currentId is not { } id) return;
        var files = _dialogs.PickFiles("Прикрепить файлы", "Все файлы|*.*");
        if (files.Count > 0) await AddFilesAsync(id, files, inlineImages: false);
    }

    /// <summary>Картинки из редактора вставляются в текст, всё остальное прикрепляется.</summary>
    private async Task AddFilesAsync(long noteId, IReadOnlyList<string> paths, bool inlineImages)
    {
        var errors = new List<string>();
        SetBusy(+1);
        try
        {
            foreach (var path in paths)
            {
                try
                {
                    if (inlineImages && noteId == _currentId && ImageService.IsInlineImage(path))
                    {
                        await _editor.InsertImageAsync(noteId, _images.SaveFromFile(path));
                        continue;
                    }

                    Status = $"Копирую «{Path.GetFileName(path)}»…";
                    await _attachments.AddAsync(noteId, path);
                    if (noteId == _currentId) LoadAttachments(noteId);
                    var item = Notes.FirstOrDefault(n => n.Id == noteId);
                    if (item is not null) item.AttachmentCount = _attachments.ListForNote(noteId).Count;
                    Status = "Файл прикреплён";
                }
                catch (Exception ex)
                {
                    _logger.Error($"Не удалось добавить файл {path}", ex);
                    errors.Add($"{Path.GetFileName(path)}: {ex.Message}");
                }
            }
        }
        finally
        {
            SetBusy(-1);
        }

        if (errors.Count > 0) _dialogs.Error("Не удалось добавить:\n" + string.Join("\n", errors.Take(10)));
    }

    private void OpenAttachment(AttachmentViewModel attachment)
    {
        if (!HasFile(attachment.Model))
        {
            _dialogs.Info("Файл вложения не найден на диске.");
            return;
        }

        if ((AttachmentService.IsRisky(attachment.FileName) ||
             AttachmentService.IsRisky(attachment.Model.StoredPath)) && !_dialogs.Confirm(
                $"«{attachment.FileName}» может запускать программы на компьютере. Открывайте только то, чему доверяете.\n\nОткрыть?"))
            return;
        _launcher.Open(_attachments.GetFullPath(attachment.Model));
    }

    private async Task SaveAttachmentAsync(AttachmentViewModel attachment)
    {
        if (!HasFile(attachment.Model))
        {
            _dialogs.Info("Файл вложения не найден на диске.");
            return;
        }

        // В имени не должно быть знаков, недопустимых в Windows.
        var name = string.Join("_", attachment.FileName.Split(Path.GetInvalidFileNameChars()));
        var target = _dialogs.PickSavePath("Сохранить копию", name, "Все файлы|*.*");
        if (target is null) return;
        var source = _attachments.GetFullPath(attachment.Model);
        SetBusy(+1);
        try
        {
            await Task.Run(() => File.Copy(source, target.Value.Path, overwrite: true));
            Status = "Копия сохранена";
        }
        finally
        {
            SetBusy(-1);
        }
    }

    private void PinAttachment(AttachmentViewModel attachment)
    {
        _attachments.SetPinned(attachment.Model, !attachment.IsPinned);
        LoadAttachments(attachment.Model.NoteId);
    }

    /// <summary>Удаляет одно или несколько вложений после одного подтверждения.</summary>
    private void RemoveAttachments(IReadOnlyList<AttachmentViewModel> items)
    {
        if (items.Count == 0)
        {
            _dialogs.Info("Выделите вложения в списке (Ctrl или Shift для нескольких).");
            return;
        }

        var question = items.Count == 1
            ? $"Удалить вложение «{items[0].FileName}»?"
            : $"Удалить выбранные вложения ({items.Count})? Это нельзя отменить.";
        if (!_dialogs.Confirm(question)) return;

        var noteId = items[0].Model.NoteId;
        var deleted = _attachments.DeleteMany(items.Select(i => i.Model));
        LoadAttachments(noteId);
        if (CurrentItem is { } item) item.AttachmentCount = Attachments.Count;
        Status = deleted == items.Count ? $"Удалено вложений: {deleted}" : $"Удалено {deleted} из {items.Count}";
    }

    private void LoadAttachments(long noteId)
    {
        if (noteId != _currentId) return;
        Attachments.Clear();
        foreach (var a in _attachments.ListForNote(noteId))
            Attachments.Add(new AttachmentViewModel(a, _icons.GetIcon(Path.GetFileName(a.StoredPath)), HasFile(a)));
        OnPropertyChanged(nameof(AttachmentsHeader));
    }

    private bool HasFile(Attachment attachment) => File.Exists(_attachments.GetFullPath(attachment));

    private async Task ExportAsync()
    {
        if (_currentId is not { } id) return;
        await FlushAsync();
        var note = _notes.Get(id);
        if (note is null) return;

        var title = string.IsNullOrWhiteSpace(note.Title) ? "Заметка" : note.Title;
        var safe = string.Join("_", title.Split(Path.GetInvalidFileNameChars())).Trim(' ', '.');
        if (safe.Length > 80) safe = safe[..80];
        // Заметка, открытая из текстового файла, по умолчанию сохраняется обратно как текст.
        var textPatterns = string.Join(";", TextFiles.Extensions.Select(x => "*" + x));
        var target = _dialogs.PickSavePath("Экспорт заметки", safe.Length == 0 ? "Заметка" : safe,
            $"Веб-страница (*.html)|*.html|Печать / PDF|*.pdf|Текстовый файл|{textPatterns}",
            TextFiles.IsTextName(safe) ? 3 : 1);
        if (target is not { } choice) return;

        var attachments = _attachments.ListForNote(id);
        if (choice.FilterIndex == 2)
        {
            // Встроенный редактор печатает через системное окно печати. PDF получится, если выбрать «Microsoft Print to PDF».
            var lines = attachments
                .Select(a => $"{(a.IsPinned ? "★ " : "")}{a.FileName} ({AttachmentService.FormatSize(a.SizeBytes)})")
                .ToList();
            if (_currentId != id) throw new IOException("Заметка сменилась во время экспорта. Повторите.");
            if (!await _editor.PrintAsync(title, lines)) return;
            Status = "Заметка отправлена на печать";
            return;
        }
        else if (choice.FilterIndex == 3)
        {
            if (_currentId != id) throw new IOException("Заметка сменилась во время экспорта. Повторите.");
            await TextFiles.WriteAsync(choice.Path, await _editor.GetTextAsync());
        }
        else
        {
            await _export.ExportAsync(note, attachments, choice.Path);
        }

        Status = "Экспорт готов: " + choice.Path;
    }

    private void OnSaved(long id)
    {
        var item = Notes.FirstOrDefault(n => n.Id == id);
        var note = _notes.Get(id);
        if (item is null || note is null) return;

        var changed = item.UpdatedAtUtc != note.UpdatedAtUtc;
        item.Title = note.Title;
        item.Preview = note.PlainText;
        item.UpdatedAtUtc = note.UpdatedAtUtc;
        if (!changed) return;

        // Изменённая заметка поднимается наверх своей группы (закреплённые или обычные).
        var target = item.IsPinned ? 0 : Notes.Count(n => n.IsPinned);
        var index = Notes.IndexOf(item);
        if (index != target) Notes.Move(index, target);
        Status = "Сохранено";
    }

    private void RaiseNoteState()
    {
        OnPropertyChanged(nameof(HasNote));
        OnPropertyChanged(nameof(IsEditorVisible));
        OnPropertyChanged(nameof(PinButtonText));
        OnPropertyChanged(nameof(HideButtonText));
        OnPropertyChanged(nameof(AttachmentsHeader));
    }

    private void SetBusy(int delta)
    {
        _busy += delta;
        OnPropertyChanged(nameof(IsBusy));
    }

    private void Run(Action action)
    {
        try
        {
            action();
        }
        catch (Exception ex)
        {
            Report(ex);
        }
    }

    private async Task RunAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            Report(ex);
        }
    }

    // ---------- папки и скрытие содержимого ----------

    private void ReloadFolders()
    {
        _syncingFolders = true;
        try
        {
            var filterId = _selectedFilter?.Id;
            var currentId = _currentFolder?.Id;
            var all = new FolderChoice(null, "Все заметки");
            var none = new FolderChoice(NoteService.NoFolder, "Без папки");
            var folders = _folders.List();

            FolderFilters.Clear();
            FolderFilters.Add(all);
            FolderFilters.Add(none);
            FolderTargets.Clear();
            FolderTargets.Add(none);
            foreach (var folder in folders)
            {
                var choice = new FolderChoice(folder.Id, folder.Name);
                FolderFilters.Add(choice);
                FolderTargets.Add(choice);
            }

            _selectedFilter = FolderFilters.FirstOrDefault(f => f.Id == filterId) ?? all;
            _currentFolder = FolderTargets.FirstOrDefault(f => f.Id == (currentId ?? NoteService.NoFolder)) ?? none;
        }
        finally
        {
            _syncingFolders = false;
        }

        OnPropertyChanged(nameof(SelectedFilter));
        OnPropertyChanged(nameof(CurrentFolder));
        OnPropertyChanged(nameof(IsRealFolderSelected));
    }

    private void SelectCurrentFolder(long? folderId)
    {
        _syncingFolders = true;
        try
        {
            _currentFolder = FolderTargets.FirstOrDefault(f => f.Id == (folderId ?? NoteService.NoFolder));
        }
        finally
        {
            _syncingFolders = false;
        }

        OnPropertyChanged(nameof(CurrentFolder));
    }

    private void NewFolder()
    {
        var name = _dialogs.Prompt("Новая папка", "Название папки:");
        if (name is null) return;
        var folder = _folders.Create(name);
        _selectedFilter = null;
        ReloadFolders();
        _syncingFolders = true;
        _selectedFilter = FolderFilters.First(f => f.Id == folder.Id);
        _syncingFolders = false;
        OnPropertyChanged(nameof(SelectedFilter));
        OnPropertyChanged(nameof(IsRealFolderSelected));
        RefreshList();
    }

    private void RenameFolder()
    {
        if (_selectedFilter is not { Id: > 0 } folder) return;
        var name = _dialogs.Prompt("Переименовать папку", "Новое название:", folder.Name);
        if (name is null) return;
        _folders.Rename(folder.Id!.Value, name);
        ReloadFolders();
    }

    private void DeleteFolder()
    {
        if (_selectedFilter is not { Id: > 0 } folder) return;
        if (!_dialogs.Confirm($"Удалить папку «{folder.Name}»? Заметки из неё не удаляются, они окажутся «Без папки».")) return;
        _folders.Delete(folder.Id!.Value);
        _selectedFilter = null;
        ReloadFolders();
        RefreshList();
    }

    private void MoveCurrentNote(long id, FolderChoice target)
    {
        _autoSave.Flush();
        _notes.SetFolder(id, target.Id);
        // Если список показывает другую папку, заметка из него пропадёт, но останется открытой.
        RefreshList();
        Status = $"Перемещено: {target.Name}";
    }

    private async Task ToggleHiddenAsync(NoteListItemViewModel? item)
    {
        var id = item?.Id ?? _currentId;
        if (id is null) return;
        await FlushAsync();
        var hidden = !(item?.IsHidden ?? _currentHidden);
        _notes.SetHidden(id.Value, hidden);
        if (id == _currentId)
        {
            _currentHidden = hidden;
            OnPropertyChanged(nameof(HideButtonText));
        }

        RefreshList();
        Status = hidden ? "Содержимое скрыто в списке до открытия заметки" : "Содержимое снова видно в списке";
    }

    private void Report(Exception ex)
    {
        _logger.Error("Ошибка операции", ex);
        _dialogs.Error(ex.Message);
    }
}

/// <summary>Пункт выбора папки. Id: null — все заметки, 0 — без папки, иначе номер папки.</summary>
public sealed record FolderChoice(long? Id, string Name)
{
    public override string ToString() => Name;
}

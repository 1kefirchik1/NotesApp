using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using NotesApp.Core.Services;
using NotesApp.Storage;
using NotesApp.Storage.Database;
using NotesApp.Storage.Files;
using NotesApp.Storage.Repositories;
using NotesApp.Ui.Services;
using NotesApp.Ui.ViewModels;
using NotesApp.Ui.Views;

namespace NotesApp.Ui;

/// <summary>Точка сборки приложения: здесь создаются все объекты и связываются слои.</summary>
public partial class App : Application
{
    // Это же имя указано в AppMutex установщика.
    private const string MutexName = "NotesApp.SingleInstance";
    private const string ActivateEventName = "NotesApp.Activate";

    private Mutex? _mutex;
    private EventWaitHandle? _activateEvent;
    private RegisteredWaitHandle? _activateWait;
    private FileLogger? _logger;
    private MainViewModel? _viewModel;
    private bool _showingError;

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _mutex = new Mutex(true, MutexName, out var isFirst);
        _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, ActivateEventName);
        if (!isFirst)
        {
            // Второй экземпляр только показывает уже открытое окно.
            AllowSetForegroundWindow(-1);
            _activateEvent.Set();
            Shutdown();
            return;
        }

        try
        {
            var paths = new AppPaths();
            paths.EnsureCreated();
            _logger = new FileLogger(paths.Logs);
            DispatcherUnhandledException += OnUnhandledException;
            TaskScheduler.UnobservedTaskException += (_, args) =>
            {
                _logger.Error("Необработанная ошибка фоновой задачи", args.Exception);
                args.SetObserved();
            };

            var factory = new SqliteConnectionFactory(paths);
            new DatabaseInitializer(factory).Initialize();

            var noteRepository = new NoteRepository(factory);
            var attachmentRepository = new AttachmentRepository(factory);
            var cleanup = new CleanupQueue(factory);
            var files = new FileStore(paths);
            var settingsStore = new JsonSettingsStore(paths);
            var settings = settingsStore.Load();

            var notes = new NoteService(noteRepository, attachmentRepository, files, cleanup);
            var attachments = new AttachmentService(attachmentRepository, files, cleanup);
            var themes = new ThemeService();
            themes.Apply(settings.DarkTheme);

            var window = new MainWindow(settings, settingsStore, themes, _logger);
            var editor = window.CreateEditorHost(paths.Images);
            var dialogs = new DialogService(window);

            _viewModel = new MainViewModel(
                notes, attachments, new ImageService(files), new HtmlExportService(files),
                editor, dialogs, new AutoSaveService(notes, _logger), themes,
                new ScreenCaptureService(), new FileIconProvider(), new FileLauncher(),
                settings, _logger);

            window.Attach(_viewModel);
            MainWindow = window;
            window.Show();

            _activateWait = ThreadPool.RegisterWaitForSingleObject(_activateEvent,
                (_, _) => Dispatcher.BeginInvoke(window.BringToFront), null, Timeout.Infinite, false);

            try
            {
                notes.RunCleanup();
            }
            catch (Exception ex)
            {
                _logger.Error("Не удалось очистить удалённые файлы", ex);
            }
        }
        catch (Exception ex)
        {
            _logger?.Error("Ошибка запуска", ex);
            MessageBox.Show($"Не удалось запустить приложение.\n\n{ex.Message}", "Заметки",
                MessageBoxButton.OK, MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    protected override void OnSessionEnding(SessionEndingCancelEventArgs e)
    {
        // Выключение компьютера: сразу записываем всё, что ещё не сохранено.
        _viewModel?.SaveNow();
        base.OnSessionEnding(e);
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _activateWait?.Unregister(null);
        _activateEvent?.Dispose();
        _mutex?.Dispose();
        base.OnExit(e);
    }

    private void OnUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        _logger?.Error("Необработанная ошибка", e.Exception);
        e.Handled = true;
        if (_showingError) return;

        _showingError = true;
        try
        {
            _viewModel?.SaveNow();
            MessageBox.Show($"Произошла ошибка:\n{e.Exception.Message}\n\nПодробности записаны в журнал.",
                "Заметки", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            _showingError = false;
        }
    }
}

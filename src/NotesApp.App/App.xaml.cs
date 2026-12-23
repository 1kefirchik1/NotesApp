using System.IO;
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
    private SingleInstance? _instance;
    private FileLogger? _logger;
    private MainViewModel? _viewModel;
    private bool _showingError;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        // Пути приводим к полным сразу: у первого экземпляра другая текущая папка.
        var startFiles = ToFullPaths(e.Args);

        _instance = new SingleInstance();
        if (!_instance.IsFirst)
        {
            // Второй экземпляр передаёт файлы уже открытому окну и закрывается.
            if (!_instance.Send(startFiles))
                MessageBox.Show("«Заметки» уже запущены, но не отвечают. Закройте их и попробуйте снова.",
                    "Заметки", MessageBoxButton.OK, MessageBoxImage.Warning);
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

            var folders = new FolderService(new FolderRepository(factory));
            var notes = new NoteService(noteRepository, attachmentRepository, files, cleanup);
            var attachments = new AttachmentService(attachmentRepository, files, cleanup);
            var themes = new ThemeService();
            themes.Apply(settings.DarkTheme);

            var window = new MainWindow(settings, settingsStore, themes, _logger);
            var editor = window.CreateEditorHost(paths.Images);
            var dialogs = new DialogService(window);

            var images = new ImageService(files);

            _viewModel = new MainViewModel(
                notes, folders, attachments, images, new FileImportService(notes, attachments, images),
                new HtmlExportService(files),
                editor, dialogs, new AutoSaveService(notes, _logger), themes,
                new ScreenCaptureService(), new FileIconProvider(), new FileLauncher(),
                settings, _logger);

            window.Attach(_viewModel);
            MainWindow = window;
            window.Show();

            var viewModel = _viewModel;
            _instance.Listen(
                paths => Dispatcher.BeginInvoke(() =>
                {
                    window.BringToFront();
                    _ = viewModel.OpenFilesAsync(paths);
                }),
                ex => _logger.Error("Не удалось принять файл от второго экземпляра", ex));

            try
            {
                notes.RunCleanup();
            }
            catch (Exception ex)
            {
                _logger.Error("Не удалось очистить удалённые файлы", ex);
            }

            // Файлы из командной строки дождутся запуска редактора.
            _ = viewModel.OpenFilesAsync(startFiles);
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
        _instance?.Dispose();
        base.OnExit(e);
    }

    private static string[] ToFullPaths(IEnumerable<string> arguments)
    {
        var result = new List<string>();
        foreach (var argument in arguments.Where(a => !string.IsNullOrWhiteSpace(a)))
        {
            try
            {
                result.Add(Path.GetFullPath(argument));
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                result.Add(argument); // об ошибке сообщит открытие файла
            }
        }

        return [.. result];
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

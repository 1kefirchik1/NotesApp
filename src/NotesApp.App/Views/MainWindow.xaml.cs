using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using NotesApp.Core.Abstractions;
using NotesApp.Core.Models;
using NotesApp.Ui.Editor;
using NotesApp.Ui.Services;
using NotesApp.Ui.ViewModels;

namespace NotesApp.Ui.Views;

public partial class MainWindow : Window
{
    private readonly AppSettings _settings;
    private readonly ISettingsStore _settingsStore;
    private readonly ThemeService _themes;
    private readonly FileLogger _logger;
    private MainViewModel? _viewModel;
    private IEditorHost? _editorHost;
    private bool _closing;
    private bool _canClose;

    public MainWindow(AppSettings settings, ISettingsStore settingsStore, ThemeService themes, FileLogger logger)
    {
        InitializeComponent();
        _settings = settings;
        _settingsStore = settingsStore;
        _themes = themes;
        _logger = logger;

        Width = Math.Clamp(settings.WindowWidth, MinWidth, Math.Max(MinWidth, SystemParameters.VirtualScreenWidth));
        Height = Math.Clamp(settings.WindowHeight, MinHeight, Math.Max(MinHeight, SystemParameters.VirtualScreenHeight));
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        if (settings.Maximized) WindowState = WindowState.Maximized;

        SourceInitialized += (_, _) => _themes.ApplyTitleBar(this);
        Loaded += OnLoaded;
    }

    public IEditorHost CreateEditorHost(string imagesFolder) =>
        _editorHost = new EditorHost(Editor, imagesFolder, _logger);

    public void Attach(MainViewModel viewModel) => DataContext = _viewModel = viewModel;

    public void BringToFront()
    {
        if (!IsVisible) return;
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            await _viewModel!.StartAsync();
        }
        catch (WebView2RuntimeNotFoundException ex)
        {
            Fail(ex, "Не найден компонент Microsoft Edge WebView2 Runtime.\n" +
                     "Скачайте его с сайта developer.microsoft.com/microsoft-edge/webview2 и запустите приложение снова.");
        }
        catch (Exception ex)
        {
            Fail(ex, "Не удалось запустить редактор.\n\n" + ex.Message);
        }
    }

    private void Fail(Exception ex, string message)
    {
        _logger.Error("Ошибка запуска редактора", ex);
        MessageBox.Show(this, message, Title, MessageBoxButton.OK, MessageBoxImage.Error);
        _canClose = true;
        Close();
    }

    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            SearchBox.Focus();
            SearchBox.SelectAll();
            e.Handled = true;
        }

        base.OnPreviewKeyDown(e);
    }

    private void OnTitleKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter) return;
        _editorHost?.Focus();
        e.Handled = true;
    }

    // Перетаскивание на заголовок или панель вложений. Над самим редактором файлы принимает WebView2.
    private void OnFileDragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        e.Effects = _viewModel?.HasNote == true ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnFileDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
        e.Handled = true;
        // Откладываем, чтобы не держать Проводник, пока идёт копирование и показываются окна.
        Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => _ = _viewModel?.AttachDroppedAsync(paths)));
    }

    // Файлы, брошенные на список слева, открываются как отдельные заметки.
    private void OnOpenDragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        e.Effects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private void OnOpenDrop(object sender, DragEventArgs e)
    {
        if (e.Data.GetData(DataFormats.FileDrop) is not string[] paths) return;
        e.Handled = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Background,
            new Action(() => _ = _viewModel?.OpenFilesAsync(paths)));
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (_canClose || _viewModel is null) return;

        e.Cancel = true;
        if (_closing) return;
        _closing = true;
        try
        {
            await Dispatcher.Yield(); // Close() нельзя вызывать изнутри самого обработчика
            if (!await _viewModel.PrepareCloseAsync()) return;
            SaveSettings();
            _canClose = true;
            Close();
        }
        finally
        {
            _closing = false;
        }
    }

    private void SaveSettings()
    {
        _settings.Maximized = WindowState == WindowState.Maximized;
        var bounds = RestoreBounds;
        if (!bounds.IsEmpty)
        {
            _settings.WindowWidth = bounds.Width;
            _settings.WindowHeight = bounds.Height;
        }

        try
        {
            _settingsStore.Save(_settings);
        }
        catch (Exception ex)
        {
            _logger.Error("Не удалось сохранить настройки", ex);
        }
    }
}

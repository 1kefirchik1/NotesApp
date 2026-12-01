using System.IO;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using NotesApp.Ui.Services;

namespace NotesApp.Ui.Editor;

/// <summary>Связь C# и редактора на странице wwwroot/index.html внутри WebView2.</summary>
public sealed class EditorHost(WebView2 view, string imagesFolder, FileLogger logger) : IEditorHost
{
    private const string AppHost = "app.notes.example";
    private const string ImageHost = "images.notes.example";
    private const string AppOrigin = "https://" + AppHost + "/";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly TaskCompletionSource _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public event Action<long, string, string>? ContentChanged;
    public event Action<string>? CommandRequested;
    public event Action<long, IReadOnlyList<string>>? FilesReceived;
    public event Action<long, byte[]>? ImageReceived;
    public event Action<string>? LinkRequested;
    public event Action<string>? Warning;
    public event Action? Reloaded;

    public async Task InitializeAsync()
    {
        // Папка профиля должна быть доступна на запись, а Program Files таковой не является.
        var profile = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NotesApp", "WebView2");
        var environment = await CoreWebView2Environment.CreateAsync(null, profile);
        await view.EnsureCoreWebView2Async(environment);

        var core = view.CoreWebView2;
        core.SetVirtualHostNameToFolderMapping(AppHost,
            Path.Combine(AppContext.BaseDirectory, "wwwroot"), CoreWebView2HostResourceAccessKind.DenyCors);
        core.SetVirtualHostNameToFolderMapping(ImageHost, imagesFolder,
            CoreWebView2HostResourceAccessKind.DenyCors);

#if !DEBUG
        core.Settings.AreDevToolsEnabled = false;
#endif
        core.Settings.AreBrowserAcceleratorKeysEnabled = false;
        core.Settings.IsStatusBarEnabled = false;
        core.Settings.IsGeneralAutofillEnabled = false;
        core.Settings.IsPasswordAutosaveEnabled = false;

        core.NavigationStarting += (_, e) =>
        {
            if (e.Uri.StartsWith(AppOrigin, StringComparison.OrdinalIgnoreCase)) return;
            e.Cancel = true; // внутри редактора чужие страницы не открываются
        };
        core.NewWindowRequested += (_, e) => e.Handled = true;
        core.WebMessageReceived += OnMessage;
        core.ProcessFailed += (_, e) =>
        {
            logger.Error("Сбой WebView2", new InvalidOperationException(e.ProcessFailedKind.ToString()));
            if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited)
                view.Dispatcher.BeginInvoke(core.Reload);
            else if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
                view.Dispatcher.BeginInvoke(() =>
                    Warning?.Invoke("Редактор аварийно закрылся. Перезапустите приложение."));
        };

        core.Navigate(AppOrigin + "index.html");
        await _ready.Task.WaitAsync(TimeSpan.FromSeconds(30));
    }

    public Task LoadNoteAsync(long noteId, string html) => CallAsync("load", noteId, html);

    public Task UnloadAsync() => CallAsync("unload");

    public async Task<EditorChange?> TakePendingAsync()
    {
        if (view.CoreWebView2 is null || !_ready.Task.IsCompletedSuccessfully) return null;
        var result = await view.CoreWebView2
            .ExecuteScriptAsync("window.editorApi.takePending()")
            .WaitAsync(TimeSpan.FromSeconds(3));
        return JsonSerializer.Deserialize<EditorChange>(result, Json);
    }

    public Task InsertImageAsync(long noteId, string url) => CallAsync("insertImage", noteId, url);

    public Task SetThemeAsync(bool dark)
    {
        view.DefaultBackgroundColor = dark
            ? System.Drawing.Color.FromArgb(28, 28, 30)
            : System.Drawing.Color.White;
        return CallAsync("setTheme", dark);
    }

    public async Task<string> GetTextAsync()
    {
        var result = await view.CoreWebView2.ExecuteScriptAsync("window.editorApi.getText()");
        return JsonSerializer.Deserialize<string>(result, Json) ?? "";
    }

    public async Task<bool> ExportPdfAsync(string path, string title, IReadOnlyList<string> attachmentLines)
    {
        await CallAsync("preparePrint", title, attachmentLines);
        try
        {
            return await view.CoreWebView2.PrintToPdfAsync(path);
        }
        finally
        {
            await CallAsync("finishPrint");
        }
    }

    public void Focus()
    {
        view.Focus();
        _ = CallAsync("focus");
    }

    private async Task CallAsync(string method, params object[] arguments)
    {
        if (view.CoreWebView2 is null) return;
        // Аргументы всегда проходят через JSON-сериализацию, поэтому содержимое заметки не станет кодом.
        var list = string.Join(",", arguments.Select(a => JsonSerializer.Serialize(a, Json)));
        await view.CoreWebView2.ExecuteScriptAsync($"window.editorApi.{method}({list})");
    }

    private void OnMessage(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!e.Source.StartsWith(AppOrigin, StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            using var document = JsonDocument.Parse(e.WebMessageAsJson);
            var message = document.RootElement.Clone();

            // Объекты файлов нужно прочитать до выхода из обработчика.
            var paths = e.AdditionalObjects?
                .OfType<CoreWebView2File>()
                .Select(f => f.Path)
                .Where(p => !string.IsNullOrEmpty(p))
                .ToArray() ?? [];

            // Диалоги нельзя открывать прямо в обработчике WebView2, поэтому откладываем.
            view.Dispatcher.BeginInvoke(() => Dispatch(message, paths));
        }
        catch (Exception ex)
        {
            logger.Error("Неверное сообщение редактора", ex);
        }
    }

    private void Dispatch(JsonElement message, string[] paths)
    {
        string Text(string name) => message.GetProperty(name).GetString() ?? "";
        long NoteId() => message.GetProperty("noteId").GetInt64();

        try
        {
            switch (Text("type"))
            {
                case "ready":
                    if (!_ready.TrySetResult()) Reloaded?.Invoke();
                    break;
                case "change":
                    ContentChanged?.Invoke(NoteId(), Text("html"), Text("text"));
                    break;
                case "command":
                    CommandRequested?.Invoke(Text("name"));
                    break;
                case "files" when paths.Length > 0:
                    FilesReceived?.Invoke(NoteId(), paths);
                    break;
                case "files":
                    Warning?.Invoke("Не удалось получить путь к файлу. Используйте кнопку «Прикрепить файл».");
                    break;
                case "image":
                    ImageReceived?.Invoke(NoteId(), Convert.FromBase64String(Text("data")));
                    break;
                case "link":
                    LinkRequested?.Invoke(Text("url"));
                    break;
                case "warning":
                    Warning?.Invoke(Text("message"));
                    break;
            }
        }
        catch (Exception ex)
        {
            logger.Error("Ошибка обработки сообщения редактора", ex);
            Warning?.Invoke(ex.Message);
        }
    }
}

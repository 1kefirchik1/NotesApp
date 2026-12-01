using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace NotesApp.Ui.Services;

/// <summary>
/// Приложение работает в одном экземпляре. Повторный запуск передаёт первому список файлов
/// через именованный канал и завершается.
/// </summary>
public sealed class SingleInstance : IDisposable
{
    // Это же имя указано в AppMutex установщика.
    private const string MutexName = "NotesApp.SingleInstance";

    private readonly Mutex _mutex;
    private readonly string _pipeName;
    private readonly CancellationTokenSource _stop = new();

    [DllImport("user32.dll")]
    private static extern bool AllowSetForegroundWindow(int processId);

    public SingleInstance()
    {
        _mutex = new Mutex(true, MutexName, out var isFirst);
        IsFirst = isFirst;
        using var process = Process.GetCurrentProcess();
        _pipeName = $"NotesApp.Open.{process.SessionId}";
    }

    public bool IsFirst { get; }

    /// <summary>Пустой список означает просьбу только показать окно.</summary>
    public bool Send(IReadOnlyList<string> paths)
    {
        try
        {
            AllowSetForegroundWindow(-1);
            using var client = new NamedPipeClientStream(".", _pipeName, PipeDirection.Out,
                PipeOptions.CurrentUserOnly);
            client.Connect(15000);
            JsonSerializer.Serialize(client, paths);
            client.Flush();
            client.WaitForPipeDrain();
            return true;
        }
        catch (Exception ex) when (ex is IOException or TimeoutException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public void Listen(Action<string[]> received, Action<Exception> failed) =>
        _ = Task.Run(() => ListenAsync(received, failed, _stop.Token));

    private async Task ListenAsync(Action<string[]> received, Action<Exception> failed, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(_pipeName, PipeDirection.In, 1,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                await server.WaitForConnectionAsync(stop);

                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
                timeout.CancelAfter(TimeSpan.FromSeconds(5));
                var paths = await JsonSerializer.DeserializeAsync<string[]>(server,
                    cancellationToken: timeout.Token);
                received(paths ?? []);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                failed(ex);
                await Task.Delay(500, CancellationToken.None);
            }
        }
    }

    public void Dispose()
    {
        _stop.Cancel();
        _mutex.Dispose();
    }
}

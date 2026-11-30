using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace NotesApp.Ui.Services;

public sealed class FileLauncher
{
    private const int NoAssociation = 1155;
    private const int Cancelled = 1223;

    /// <summary>Открывает файл системным приложением. Если его нет, показывает файл в Проводнике.</summary>
    public void Open(string path)
    {
        if (!File.Exists(path))
            throw new FileNotFoundException("Файл не найден в хранилище. Возможно, его удалили вручную.", path);

        try
        {
            Process.Start(new ProcessStartInfo(path)
            {
                UseShellExecute = true,
                WorkingDirectory = Path.GetDirectoryName(path)!
            });
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == NoAssociation)
        {
            Process.Start("explorer.exe", $"/select,\"{path}\"");
        }
        catch (Win32Exception ex) when (ex.NativeErrorCode == Cancelled)
        {
            // Пользователь сам отменил запуск.
        }
    }

    /// <summary>Открывает только веб-ссылки и почту, остальные схемы игнорируются.</summary>
    public void OpenLink(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps &&
            uri.Scheme != Uri.UriSchemeMailto) return;

        Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
    }
}

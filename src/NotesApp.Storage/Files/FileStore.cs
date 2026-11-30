using NotesApp.Core.Abstractions;
using NotesApp.Core.Models;

namespace NotesApp.Storage.Files;

public sealed class FileStore(AppPaths paths) : IFileStore
{
    private const int MaxFileNameLength = 120;

    public async Task<(string StoredPath, long SizeBytes)> ImportAttachmentAsync(
        string sourcePath, CancellationToken ct = default)
    {
        var source = new FileInfo(sourcePath);
        EnsureFreeSpace(source.Length);

        // Своя папка на каждый файл: имена не конфликтуют, а при открытии видно настоящее имя.
        var folder = Guid.NewGuid().ToString("N");
        var storedPath = Path.Combine(folder, SafeName(source.Name));
        var target = GetFullPath(StoredFileKind.Attachment, storedPath);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);

        try
        {
            // File.Copy сохраняет на NTFS метку "файл из интернета", поэтому защита Windows не теряется.
            await Task.Run(() => File.Copy(sourcePath, target), ct);
            File.SetAttributes(target, FileAttributes.Normal);
            return (storedPath, new FileInfo(target).Length);
        }
        catch
        {
            TryDelete(StoredFileKind.Attachment, storedPath);
            throw;
        }
    }

    public string SaveImage(byte[] data, string extension)
    {
        var name = Guid.NewGuid().ToString("N") + extension;
        var target = GetFullPath(StoredFileKind.Image, name);
        var temp = target + ".tmp";
        try
        {
            File.WriteAllBytes(temp, data);
            File.Move(temp, target);
            return name;
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    public byte[]? TryReadImage(string imageName)
    {
        try
        {
            return File.ReadAllBytes(GetFullPath(StoredFileKind.Image, imageName));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public string GetFullPath(StoredFileKind kind, string storedPath)
    {
        var root = Path.GetFullPath(kind == StoredFileKind.Image ? paths.Images : paths.Files);
        var full = Path.GetFullPath(Path.Combine(root, storedPath));
        // Защита от путей вида "..\..\" в повреждённой или подменённой базе.
        if (!full.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Недопустимый путь к файлу.");
        return full;
    }

    public bool TryDelete(StoredFileKind kind, string storedPath)
    {
        try
        {
            var full = GetFullPath(kind, storedPath);
            if (File.Exists(full))
            {
                File.SetAttributes(full, FileAttributes.Normal);
                File.Delete(full);
            }

            if (kind == StoredFileKind.Attachment)
            {
                var folder = Path.GetDirectoryName(full)!;
                var isOwnFolder = !string.Equals(folder, Path.GetFullPath(paths.Files),
                    StringComparison.OrdinalIgnoreCase);
                if (isOwnFolder && Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any())
                    Directory.Delete(folder);
            }

            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string SafeName(string name)
    {
        if (name.Length <= MaxFileNameLength) return name;
        var extension = Path.GetExtension(name);
        if (extension.Length > 20) extension = "";
        return name[..(MaxFileNameLength - extension.Length)].TrimEnd(' ', '.') + extension;
    }

    private void EnsureFreeSpace(long required)
    {
        var root = Path.GetPathRoot(Path.GetFullPath(paths.Files));
        if (string.IsNullOrEmpty(root) || root.StartsWith(@"\\", StringComparison.Ordinal)) return;
        if (new DriveInfo(root).AvailableFreeSpace < required + 50L * 1024 * 1024)
            throw new IOException("Недостаточно свободного места на диске.");
    }
}

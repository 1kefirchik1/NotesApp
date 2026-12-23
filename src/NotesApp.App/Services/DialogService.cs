using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Win32;
using NotesApp.Ui.Views;

namespace NotesApp.Ui.Services;

public sealed class DialogService(Window owner)
{
    private const string Caption = "Заметки";

    [DllImport("user32.dll")]
    private static extern bool IsWindowEnabled(IntPtr window);

    public Window Owner => owner;

    /// <summary>Открыт диалог или идёт снимок экрана: переключать заметку сейчас нельзя.</summary>
    public bool IsBlocking => !owner.IsVisible || !IsWindowEnabled(new WindowInteropHelper(owner).Handle);

    public void Info(string message) =>
        MessageBox.Show(owner, message, Caption, MessageBoxButton.OK, MessageBoxImage.Information);

    public void Error(string message) =>
        MessageBox.Show(owner, message, Caption, MessageBoxButton.OK, MessageBoxImage.Warning);

    public bool Confirm(string message) =>
        MessageBox.Show(owner, message, Caption, MessageBoxButton.YesNo, MessageBoxImage.Question,
            MessageBoxResult.No) == MessageBoxResult.Yes;

    /// <summary>Спрашивает одну строку текста. null, если человек отказался.</summary>
    public string? Prompt(string title, string label, string initial = "")
    {
        var window = new InputWindow(title, label, initial) { Owner = owner };
        return window.ShowDialog() == true ? window.Value : null;
    }

    public IReadOnlyList<string> PickFiles(string title, string filter)
    {
        var dialog = new OpenFileDialog { Title = title, Filter = filter, Multiselect = true };
        return dialog.ShowDialog(owner) == true ? dialog.FileNames : [];
    }

    /// <summary>Возвращает путь и номер выбранного фильтра (с 1) или null.</summary>
    public (string Path, int FilterIndex)? PickSavePath(string title, string fileName, string filter,
        int filterIndex = 1)
    {
        var dialog = new SaveFileDialog
        {
            Title = title, FileName = fileName, Filter = filter, FilterIndex = filterIndex
        };
        return dialog.ShowDialog(owner) == true ? (dialog.FileName, dialog.FilterIndex) : null;
    }
}

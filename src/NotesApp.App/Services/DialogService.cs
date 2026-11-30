using System.Windows;
using Microsoft.Win32;

namespace NotesApp.Ui.Services;

public sealed class DialogService(Window owner)
{
    private const string Caption = "Заметки";

    public Window Owner => owner;

    public void Info(string message) =>
        MessageBox.Show(owner, message, Caption, MessageBoxButton.OK, MessageBoxImage.Information);

    public void Error(string message) =>
        MessageBox.Show(owner, message, Caption, MessageBoxButton.OK, MessageBoxImage.Warning);

    public bool Confirm(string message) =>
        MessageBox.Show(owner, message, Caption, MessageBoxButton.YesNo, MessageBoxImage.Question,
            MessageBoxResult.No) == MessageBoxResult.Yes;

    public IReadOnlyList<string> PickFiles(string title, string filter)
    {
        var dialog = new OpenFileDialog { Title = title, Filter = filter, Multiselect = true };
        return dialog.ShowDialog(owner) == true ? dialog.FileNames : [];
    }

    /// <summary>Возвращает путь и номер выбранного фильтра (с 1) или null.</summary>
    public (string Path, int FilterIndex)? PickSavePath(string title, string fileName, string filter)
    {
        var dialog = new SaveFileDialog { Title = title, FileName = fileName, Filter = filter };
        return dialog.ShowDialog(owner) == true ? (dialog.FileName, dialog.FilterIndex) : null;
    }
}

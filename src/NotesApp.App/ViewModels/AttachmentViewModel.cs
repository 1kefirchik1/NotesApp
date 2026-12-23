using System.Windows.Media;
using NotesApp.Core.Models;
using NotesApp.Core.Services;

namespace NotesApp.Ui.ViewModels;

public sealed class AttachmentViewModel(Attachment model, ImageSource? icon, bool available)
{
    public Attachment Model { get; } = model;
    public ImageSource? Icon { get; } = icon;
    public string FileName => Model.FileName;
    public string SizeText => AttachmentService.FormatSize(Model.SizeBytes) +
                              (available ? "" : " · файл не найден");
    public bool IsPinned => Model.IsPinned;
    public string StarText => IsPinned ? "Открепить" : "Закрепить";
    public string StarTip => IsPinned ? "Открепить вложение" : "Закрепить вложение наверху";
}

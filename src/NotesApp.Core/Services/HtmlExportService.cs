using System.Net;
using System.Text;
using NotesApp.Core.Abstractions;
using NotesApp.Core.Models;

namespace NotesApp.Core.Services;

/// <summary>Экспорт в один самодостаточный HTML: картинки встраиваются внутрь файла.</summary>
public sealed class HtmlExportService(IFileStore files)
{
    private const string Css = """
        body{font:15px/1.55 "Segoe UI",sans-serif;max-width:800px;margin:32px auto;padding:0 16px;color:#1c1c1e;overflow-wrap:anywhere}
        img{max-width:100%;height:auto}
        ul.checklist{list-style:none;padding-left:4px}
        ul.checklist>li{position:relative;padding-left:28px}
        ul.checklist>li::before{content:"";position:absolute;left:2px;top:.3em;width:13px;height:13px;border:1.5px solid #555;border-radius:3px}
        ul.checklist>li[data-checked="true"]{color:#777;text-decoration:line-through}
        ul.checklist>li[data-checked="true"]::before{content:"✓";font-size:12px;line-height:13px;text-align:center}
        pre{white-space:pre-wrap}
        .files{margin-top:32px;border-top:1px solid #ccc}
        """;

    public async Task ExportAsync(Note note, IReadOnlyList<Attachment> attachments, string targetPath,
        CancellationToken ct = default)
    {
        await File.WriteAllTextAsync(targetPath, Build(note, attachments), new UTF8Encoding(false), ct);
    }

    public string Build(Note note, IReadOnlyList<Attachment> attachments)
    {
        var title = WebUtility.HtmlEncode(string.IsNullOrWhiteSpace(note.Title) ? "Без названия" : note.Title);

        var body = ImageService.UrlPattern.Replace(note.Content, match =>
        {
            var name = match.Groups[1].Value;
            var data = files.TryReadImage(name);
            if (data is null) return "";
            var mime = Path.GetExtension(name) switch
            {
                ".png" => "image/png",
                ".jpg" => "image/jpeg",
                ".gif" => "image/gif",
                ".webp" => "image/webp",
                _ => "image/bmp"
            };
            return $"data:{mime};base64,{Convert.ToBase64String(data)}";
        });

        var html = new StringBuilder()
            .AppendLine("<!doctype html>")
            .AppendLine("<html lang=\"ru\"><head><meta charset=\"utf-8\">")
            .AppendLine("<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; img-src data:; style-src 'unsafe-inline'\">")
            .AppendLine($"<title>{title}</title><style>{Css}</style></head><body>")
            .AppendLine($"<h1>{title}</h1>")
            .AppendLine($"<main>{body}</main>");

        if (attachments.Count > 0)
        {
            html.AppendLine("<section class=\"files\"><h3>Вложения (сами файлы в экспорт не входят)</h3><ul>");
            foreach (var a in attachments)
            {
                var star = a.IsPinned ? "★ " : "";
                html.AppendLine($"<li>{star}{WebUtility.HtmlEncode(a.FileName)} ({AttachmentService.FormatSize(a.SizeBytes)})</li>");
            }

            html.AppendLine("</ul></section>");
        }

        return html.AppendLine("</body></html>").ToString();
    }
}

using System.IO.Compression;
using System.Security.Cryptography;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;

namespace Aurora.Work;

// Pure file processing: no model, UI, shell, credentials or external fetching.
public sealed class OfficeEngine
{
    public static string Format(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".docx" => "docx", ".xlsx" => "xlsx", ".pptx" => "pptx",
        _ => throw new InvalidDataException("仅支持 .docx、.xlsx、.pptx；旧格式和宏文件请先转换。")
    };
    public static string Hash(string path)
    { using var file = File.OpenRead(path); return Convert.ToHexString(SHA256.HashData(file)); }
    public void Create(string path, string json, CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        var spec = OfficeJson.Parse<OfficeSpec>(json); OfficeJson.Text(spec.Title, 160);
        if (string.IsNullOrWhiteSpace(spec.Title)) throw new InvalidDataException("需要成果标题。");
        switch (Format(path))
        {
            case "docx": WordFile.Create(path, spec, cancellation); break;
            case "xlsx": SheetFile.Create(path, spec, cancellation); break;
            case "pptx": SlideFile.Create(path, spec, cancellation); break;
        }
        cancellation.ThrowIfCancellationRequested();
        Verify(path, []);
    }
    public void Edit(string source, string destination, string json, CancellationToken cancellation)
    {
        Guard(source);
        if (Format(source) != Format(destination)) throw new InvalidDataException("局部修改必须保留原文件格式。");
        var edits = OfficeJson.Parse<OfficeEdits>(json);
        if ((edits.Replace is null || edits.Replace.Length == 0) && (edits.Sheets is null || edits.Sheets.Length == 0))
            throw new InvalidDataException("没有指定修改内容。");
        cancellation.ThrowIfCancellationRequested(); File.Copy(source, destination, false);
        switch (Format(source))
        {
            case "docx": WordFile.Edit(destination, edits, cancellation); break;
            case "xlsx": SheetFile.Edit(destination, edits, cancellation); break;
            case "pptx": SlideFile.Edit(destination, edits, cancellation); break;
        }
        cancellation.ThrowIfCancellationRequested(); Verify(destination, []);
    }
    public OfficeRead Read(string path, int start, int count)
    {
        Guard(path);
        if (start < 0 || count is < 1 or > 80) throw new ArgumentException("读取范围无效。");
        var lines = Lines(path);
        if (start > lines.Length) throw new ArgumentException("读取起点超过文件内容。");
        var selected = new List<string>(); var length = 0;
        foreach (var line in lines.Skip(start).Take(count))
        {
            var text = line.Length > 3000 ? line[..3000] + " [内容截断]" : line;
            if (length + text.Length > 10000) break;
            selected.Add(text); length += text.Length;
        }
        return new(Format(path), lines.Length, start, start + selected.Count < lines.Length, [.. selected]);
    }
    public OfficeCheck Verify(string path, string[] expected)
    {
        Guard(path);
        using OpenXmlPackage document = Format(path) switch
        {
            "docx" => WordprocessingDocument.Open(path, false),
            "xlsx" => SpreadsheetDocument.Open(path, false),
            _ => PresentationDocument.Open(path, false)
        };
        var errors = new OpenXmlValidator().Validate(document).Take(4).ToArray();
        if (errors.Length != 0) throw new InvalidDataException("Office结构检查未通过：" + string.Join("; ", errors.Select(e => e.Path?.XPath + ": " + e.Description)));
        var lines = Lines(path);
        if (lines.Length == 0) throw new InvalidDataException("办公文件没有可读取内容。");
        foreach (var text in expected)
        {
            OfficeJson.Text(text, 500);
            if (string.IsNullOrWhiteSpace(text) || !lines.Any(line => line.Contains(text, StringComparison.Ordinal)))
                throw new InvalidDataException("成果内容未匹配：" + text);
        }
        var evidence = new List<string> { "Office结构有效；文件已重新打开并读取" };
        if (Format(path) == "xlsx") evidence.Add(SheetFile.CheckFormulas(path));
        if (expected.Length != 0) evidence.Add("实际内容匹配：" + string.Join("、", expected));
        evidence.Add("内容预览可用；版面未由Office渲染验收");
        return new(Format(path), Hash(path), new FileInfo(path).Length, lines.Length, [.. evidence]);
    }
    public string Preview(string path)
    {
        Guard(path); var lines = Lines(path);
        string Escape(string s) => System.Net.WebUtility.HtmlEncode(s);
        return "<!doctype html><html lang='zh-CN'><meta charset='utf-8'><meta http-equiv='Content-Security-Policy' content=\"default-src 'none'; style-src 'unsafe-inline'\"><title>内容预览</title><style>body{font:16px/1.6 'Segoe UI','Microsoft YaHei',sans-serif;color:#202124;background:#fff;margin:32px}h1{font-size:22px}pre{white-space:pre-wrap;overflow-wrap:anywhere;border-bottom:1px solid #ddd;padding:10px 0}</style><h1>" +
            Escape(Path.GetFileName(path)) + "</h1><p>内容预览 · 版面以 Word、Excel 或 PowerPoint 打开为准</p>" +
            string.Concat(lines.Take(2000).Select(line => "<pre>" + Escape(line) + "</pre>")) +
            (lines.Length > 2000 ? "<p>其余内容请打开原文件查看。</p>" : "") + "</html>";
    }
    private static string[] Lines(string path) => Format(path) switch
    { "docx" => WordFile.Read(path), "xlsx" => SheetFile.Read(path), _ => SlideFile.Read(path) };
    private static void Guard(string path)
    {
        _ = Format(path);
        if (!File.Exists(path)) throw new FileNotFoundException("办公文件不存在。");
        if (new FileInfo(path).Length > 20 * 1024 * 1024) throw new InvalidDataException("办公文件超过20MiB。");
        using var zip = ZipFile.OpenRead(path);
        if (zip.Entries.Count > 3000 || zip.Entries.Sum(e => e.Length) > 100 * 1024 * 1024 ||
            zip.Entries.Any(e => e.FullName.Contains("vbaProject", StringComparison.OrdinalIgnoreCase) ||
                e.FullName.Contains("/embeddings/", StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("办公包过大或含有宏/嵌入对象，不执行处理。");
    }
}

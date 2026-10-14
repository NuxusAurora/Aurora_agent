using System.Text.Json;
using System.Text.Json.Serialization;

namespace Aurora.Work;

public sealed record OfficeBlock(string Kind, string? Text = null, string[][]? Rows = null);
public sealed record OfficeCell(string Address, JsonElement? Value = null, string? Formula = null, string? NumberFormat = null);
public sealed record OfficeChart(string Title, string Categories, string Values);
public sealed record OfficeSheet(string Name, JsonElement[][]? Rows = null, OfficeCell[]? Cells = null, OfficeChart[]? Charts = null);
public sealed record OfficeSlide(string Title, string[]? Paragraphs = null, string[][]? Rows = null, string? Notes = null);
public sealed record OfficeSpec(string Title, OfficeBlock[]? Blocks = null, OfficeSheet[]? Sheets = null, OfficeSlide[]? Slides = null);
public sealed record TextEdit(string OldText, string NewText);
public sealed record SheetEdit(string Sheet, OfficeCell[] Cells);
public sealed record OfficeEdits(TextEdit[]? Replace = null, SheetEdit[]? Sheets = null);
public sealed record OfficeRead(string Format, int Total, int Start, bool Truncated, string[] Content);
public sealed record OfficeCheck(string Format, string Sha256, long Bytes, int Units, string[] Evidence, bool LayoutVerified = false);

public static class OfficeJson
{
    public static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        MaxDepth = 16
    };
    public static T Parse<T>(string json) => JsonSerializer.Deserialize<T>(json, Options) ?? throw new InvalidDataException("办公内容不能为空。");
    public static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);
    internal static void Text(string? value, int max = 8000)
    {
        if (value is null || value.Length > max || value.Any(c => char.IsControl(c) && c is not ('\n' or '\r' or '\t')))
            throw new InvalidDataException("办公文本长度或字符无效。");
    }
    internal static void Rows(string[][] rows, int columns = 20)
    {
        if (rows.Length is < 1 or > 200 || rows[0].Length is < 1 || rows[0].Length > columns ||
            rows.Any(r => r is null || r.Length != rows[0].Length))
            throw new InvalidDataException("表格行列无效。");
        foreach (var row in rows) foreach (var cell in row) Text(cell, 2000);
    }
}

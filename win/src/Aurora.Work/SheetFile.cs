using System.Text.Json;
using System.Text.RegularExpressions;
using ClosedXML.Excel;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using C = DocumentFormat.OpenXml.Drawing.Charts;
using D = DocumentFormat.OpenXml.Drawing;
using S = DocumentFormat.OpenXml.Spreadsheet;
using X = DocumentFormat.OpenXml.Drawing.Spreadsheet;

namespace Aurora.Work;

internal static partial class SheetFile
{
    [GeneratedRegex(@"^[A-Z]{1,3}[1-9][0-9]{0,5}$")] private static partial Regex AddressPattern();
    internal static void Create(string path, OfficeSpec spec, CancellationToken cancellation)
    {
        if (spec.Blocks is not null || spec.Slides is not null || spec.Sheets is not { Length: > 0 and <= 20 })
            throw new InvalidDataException("Excel需要sheets，不能混入blocks/slides。");
        using (var book = new XLWorkbook())
        {
            foreach (var sheet in spec.Sheets)
            {
                cancellation.ThrowIfCancellationRequested(); OfficeJson.Text(sheet.Name, 31);
                var page = book.AddWorksheet(sheet.Name);
                if (sheet.Rows is { } rows)
                {
                    if (rows.Length > 1000 || rows.Any(r => r is null || r.Length > 50)) throw new InvalidDataException("Excel行列过多。");
                    for (var r = 0; r < rows.Length; r++) for (var c = 0; c < rows[r].Length; c++) SetValue(page.Cell(r + 1, c + 1), rows[r][c]);
                }
                foreach (var cell in sheet.Cells ?? []) SetCell(page, cell);
                var used = page.RangeUsed() ?? throw new InvalidDataException("工作表不能为空。");
                used.Style.Font.FontName = "Microsoft YaHei";
                used.Style.Font.FontSize = 11;
                used.Style.Alignment.Vertical = XLAlignmentVerticalValues.Center;
                used.Style.Alignment.WrapText = true;
                page.Row(used.FirstRow().RowNumber()).Style.Font.Bold = true;
                page.Row(used.FirstRow().RowNumber()).Style.Fill.BackgroundColor = XLColor.FromHtml("#E5E7EB");
                page.ColumnsUsed().Width = 20;
                page.RowsUsed().Height = 24;
                page.SheetView.FreezeRows(1);
                page.PageSetup.PageOrientation = XLPageOrientation.Landscape;
                page.PageSetup.FitToPages(1, 0);
            }
            Save(book, path);
        }
        foreach (var sheet in spec.Sheets) foreach (var chart in sheet.Charts ?? []) AddChart(path, sheet.Name, chart);
    }
    private static void SetValue(IXLCell cell, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.String: var text = value.GetString()!; OfficeJson.Text(text, 4000); cell.Value = text; break;
            case JsonValueKind.Number: if (!value.TryGetDouble(out var number) || !double.IsFinite(number)) throw new InvalidDataException("数值无效。"); cell.Value = number; break;
            case JsonValueKind.True: cell.Value = true; break;
            case JsonValueKind.False: cell.Value = false; break;
            case JsonValueKind.Null: cell.Clear(XLClearOptions.Contents); break;
            default: throw new InvalidDataException("单元格值只能是文本、数值、布尔或null；公式通过formula字段指定。");
        }
    }
    private static void SetCell(IXLWorksheet sheet, OfficeCell spec)
    {
        if (!AddressPattern().IsMatch(spec.Address)) throw new InvalidDataException("单元格地址无效。");
        var cell = sheet.Cell(spec.Address);
        if (cell.Address.ColumnNumber > 200 || cell.Address.RowNumber > 10000) throw new InvalidDataException("单元格超出办公处理范围。");
        if (spec.Formula is not null && spec.Value is not null) throw new InvalidDataException("value和formula只能指定一个。");
        if (spec.Formula is { } formula)
        {
            OfficeJson.Text(formula, 2000);
            if (formula.Contains('[') || formula.Contains(']') || string.IsNullOrWhiteSpace(formula)) throw new InvalidDataException("不支持外部工作簿公式。");
            cell.FormulaA1 = formula.TrimStart('=');
        }
        else if (spec.Value is { } value) SetValue(cell, value);
        else throw new InvalidDataException("单元格修改需要value或formula。");
        if (spec.NumberFormat is { } format) { OfficeJson.Text(format, 80); cell.Style.NumberFormat.Format = format; }
    }
    private static void Save(XLWorkbook book, string path)
    {
        book.RecalculateAllFormulas();
        foreach (var cell in book.Worksheets.SelectMany(s => s.CellsUsed()).Where(c => c.HasFormula))
            if (cell.Value.IsError) throw new InvalidDataException("Excel公式计算失败：" + cell.Address + " " + cell.Value);
        book.SaveAs(path, new SaveOptions { EvaluateFormulasBeforeSaving = true, ValidatePackage = true });
    }
    internal static string[] Read(string path)
    {
        using var book = new XLWorkbook(path);
        return book.Worksheets.SelectMany(sheet => new[] { "工作表：" + sheet.Name }.Concat(sheet.RowsUsed().Select(row =>
            string.Join(" | ", row.CellsUsed().Select(cell => cell.Address + ": " + cell.GetFormattedString() + (cell.HasFormula ? " [=" + cell.FormulaA1 + "]" : "")))))).ToArray();
    }
    internal static string CheckFormulas(string path)
    {
        using var book = new XLWorkbook(path); book.RecalculateAllFormulas(); var count = 0;
        foreach (var cell in book.Worksheets.SelectMany(s => s.CellsUsed()).Where(c => c.HasFormula))
        { if (cell.Value.IsError) throw new InvalidDataException("Excel公式错误：" + cell.Address + " " + cell.Value); count++; }
        return "已重新计算并核对 " + count + " 个公式，无公式错误";
    }
    internal static void Edit(string path, OfficeEdits edits, CancellationToken cancellation)
    {
        if (edits.Replace is not null || edits.Sheets is not { Length: > 0 and <= 20 }) throw new InvalidDataException("Excel修改需要sheets。");
        using var book = new XLWorkbook(path);
        foreach (var edit in edits.Sheets)
        {
            cancellation.ThrowIfCancellationRequested();
            if (!book.TryGetWorksheet(edit.Sheet, out var sheet)) throw new InvalidDataException("指定工作表不存在。");
            if (edit.Cells is not { Length: > 0 and <= 1000 }) throw new InvalidDataException("单元格修改数量无效。");
            foreach (var cell in edit.Cells) SetCell(sheet, cell);
        }
        Save(book, path);
        RefreshChartCaches(path);
    }
    private static void RefreshChartCaches(string path)
    {
        using var workbook = new XLWorkbook(path);
        using var document = SpreadsheetDocument.Open(path, true);
        foreach (var chart in document.WorkbookPart!.WorksheetParts.SelectMany(p => p.DrawingsPart?.ChartParts ?? []))
        {
            foreach (var reference in chart.ChartSpace.Descendants<C.NumberReference>())
            {
                var cells = ChartCells(workbook, reference.Formula!.Text).ToArray();
                var cache = new C.NumberingCache(new C.FormatCode("General"), new C.PointCount { Val = (uint)cells.Length });
                for (var i = 0; i < cells.Length; i++) cache.Append(new C.NumericPoint(new C.NumericValue(cells[i].GetDouble().ToString(System.Globalization.CultureInfo.InvariantCulture))) { Index = (uint)i });
                reference.NumberingCache = cache;
            }
            foreach (var reference in chart.ChartSpace.Descendants<C.StringReference>())
            {
                var cells = ChartCells(workbook, reference.Formula!.Text).ToArray();
                var cache = new C.StringCache(new C.PointCount { Val = (uint)cells.Length });
                for (var i = 0; i < cells.Length; i++) cache.Append(new C.StringPoint(new C.NumericValue(cells[i].GetFormattedString())) { Index = (uint)i });
                reference.StringCache = cache;
            }
            chart.ChartSpace.Save();
        }
    }
    private static IEnumerable<IXLCell> ChartCells(XLWorkbook workbook, string formula)
    {
        var separator = formula.LastIndexOf('!');
        if (separator < 1 || formula.Contains('[')) throw new InvalidDataException("无法安全更新图表引用，未发布修改。");
        var sheet = formula[..separator].Trim('\'').Replace("''", "'");
        return workbook.Worksheet(sheet).Range(formula[(separator + 1)..]).Cells();
    }
    private static void AddChart(string path, string sheetName, OfficeChart chart)
    {
        OfficeJson.Text(chart.Title, 120);
        string[] labels; double[] values; string categories; string valueRange;
        using (var book = new XLWorkbook(path))
        {
            var page = book.Worksheet(sheetName);
            var cat = page.Range(chart.Categories); var val = page.Range(chart.Values);
            if (cat.ColumnCount() != 1 || val.ColumnCount() != 1 || cat.RowCount() != val.RowCount() || cat.RowCount() is < 1 or > 100)
                throw new InvalidDataException("图表需要同等长度的单列分类/数值区域，至多100项。");
            labels = cat.Cells().Select(c => c.GetString()).ToArray(); values = val.Cells().Select(c => c.GetDouble()).ToArray();
            var prefix = "'" + sheetName.Replace("'", "''") + "'!";
            categories = prefix + cat.RangeAddress.ToStringFixed(); valueRange = prefix + val.RangeAddress.ToStringFixed();
        }
        using var document = SpreadsheetDocument.Open(path, true);
        var bookPart = document.WorkbookPart!;
        var sheet = bookPart.Workbook.Sheets!.Elements<S.Sheet>().Single(s => s.Name == sheetName);
        var part = (WorksheetPart)bookPart.GetPartById(sheet.Id!);
        var drawing = part.DrawingsPart ?? part.AddNewPart<DrawingsPart>();
        drawing.WorksheetDrawing ??= new X.WorksheetDrawing();
        if (part.Worksheet.GetFirstChild<S.Drawing>() is null) part.Worksheet.AddChild(new S.Drawing { Id = part.GetIdOfPart(drawing) }, true);
        var chartPart = drawing.AddNewPart<ChartPart>();
        var labelCache = new C.StringCache(new C.PointCount { Val = (uint)labels.Length });
        var valueCache = new C.NumberingCache(new C.FormatCode("General"), new C.PointCount { Val = (uint)values.Length });
        for (var i = 0; i < labels.Length; i++)
        {
            labelCache.Append(new C.StringPoint(new C.NumericValue(labels[i])) { Index = (uint)i });
            valueCache.Append(new C.NumericPoint(new C.NumericValue(values[i].ToString(System.Globalization.CultureInfo.InvariantCulture))) { Index = (uint)i });
        }
        var series = new C.BarChartSeries(new C.Index { Val = 0 }, new C.Order { Val = 0 },
            new C.SeriesText(new C.NumericValue(chart.Title)),
            new C.CategoryAxisData(new C.StringReference(new C.Formula(categories), labelCache)),
            new C.Values(new C.NumberReference(new C.Formula(valueRange), valueCache)));
        chartPart.ChartSpace = new C.ChartSpace(new C.EditingLanguage { Val = "zh-CN" }, new C.Chart(new C.AutoTitleDeleted { Val = true },
            new C.PlotArea(new C.Layout(), new C.BarChart(new C.BarDirection { Val = C.BarDirectionValues.Column }, new C.BarGrouping { Val = C.BarGroupingValues.Clustered },
                series, new C.AxisId { Val = 1 }, new C.AxisId { Val = 2 }),
                new C.CategoryAxis(new C.AxisId { Val = 1 }, new C.Scaling(new C.Orientation { Val = C.OrientationValues.MinMax }),
                    new C.AxisPosition { Val = C.AxisPositionValues.Bottom }, new C.CrossingAxis { Val = 2 }, new C.Crosses { Val = C.CrossesValues.AutoZero }, new C.AutoLabeled { Val = true }, new C.LabelAlignment { Val = C.LabelAlignmentValues.Center }, new C.LabelOffset { Val = 100 }),
                new C.ValueAxis(new C.AxisId { Val = 2 }, new C.Scaling(new C.Orientation { Val = C.OrientationValues.MinMax }),
                    new C.AxisPosition { Val = C.AxisPositionValues.Left }, new C.MajorGridlines(), new C.NumberingFormat { FormatCode = "General", SourceLinked = true },
                    new C.CrossingAxis { Val = 1 }, new C.Crosses { Val = C.CrossesValues.AutoZero }, new C.CrossBetween { Val = C.CrossBetweenValues.Between })), new C.PlotVisibleOnly { Val = true }));
        var index = (uint)drawing.WorksheetDrawing.ChildElements.Count + 1;
        drawing.WorksheetDrawing.Append(new X.TwoCellAnchor(
            new X.FromMarker(new X.ColumnId("6"), new X.ColumnOffset("0"), new X.RowId(((index - 1) * 16 + 1).ToString()), new X.RowOffset("0")),
            new X.ToMarker(new X.ColumnId("15"), new X.ColumnOffset("0"), new X.RowId((index * 16).ToString()), new X.RowOffset("0")),
            new X.GraphicFrame(new X.NonVisualGraphicFrameProperties(new X.NonVisualDrawingProperties { Id = index, Name = chart.Title }, new X.NonVisualGraphicFrameDrawingProperties()),
                new X.Transform(new D.Offset { X = 0, Y = 0 }, new D.Extents { Cx = 0, Cy = 0 }),
                new D.Graphic(new D.GraphicData(new C.ChartReference { Id = drawing.GetIdOfPart(chartPart) }) { Uri = "http://schemas.openxmlformats.org/drawingml/2006/chart" })) { Macro = "" }, new X.ClientData()));
        drawing.WorksheetDrawing.Save(); part.Worksheet.Save(); chartPart.ChartSpace.Save();
    }
}

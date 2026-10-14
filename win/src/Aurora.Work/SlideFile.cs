using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using ClosedXML.Excel;
using P = DocumentFormat.OpenXml.Presentation;
using D = DocumentFormat.OpenXml.Drawing;

namespace Aurora.Work;

internal static class SlideFile
{
    internal static void Create(string path, OfficeSpec spec, CancellationToken cancellation)
    {
        if (spec.Blocks is not null || spec.Sheets is not null || spec.Slides is not { Length: > 0 and <= 60 })
            throw new InvalidDataException("PPT需要slides，不能混入blocks/sheets。");
        using var document = PresentationDocument.Create(path, PresentationDocumentType.Presentation);
        var presentation = document.AddPresentationPart();
        presentation.Presentation = new P.Presentation();
        var master = presentation.AddNewPart<SlideMasterPart>();
        master.SlideMaster = new P.SlideMaster(new P.CommonSlideData(Tree()),
            new P.ColorMap { Background1 = D.ColorSchemeIndexValues.Light1, Text1 = D.ColorSchemeIndexValues.Dark1,
                Background2 = D.ColorSchemeIndexValues.Light2, Text2 = D.ColorSchemeIndexValues.Dark2,
                Accent1 = D.ColorSchemeIndexValues.Accent1, Accent2 = D.ColorSchemeIndexValues.Accent2, Accent3 = D.ColorSchemeIndexValues.Accent3,
                Accent4 = D.ColorSchemeIndexValues.Accent4, Accent5 = D.ColorSchemeIndexValues.Accent5, Accent6 = D.ColorSchemeIndexValues.Accent6,
                Hyperlink = D.ColorSchemeIndexValues.Hyperlink, FollowedHyperlink = D.ColorSchemeIndexValues.FollowedHyperlink });
        var layout = master.AddNewPart<SlideLayoutPart>();
        layout.SlideLayout = new P.SlideLayout(new P.CommonSlideData(Tree()), new P.ColorMapOverride(new D.MasterColorMapping()))
        { Type = P.SlideLayoutValues.Blank, Preserve = true };
        layout.AddPart(master);
        master.SlideMaster.Append(new P.SlideLayoutIdList(new P.SlideLayoutId { Id = 2147483649U, RelationshipId = master.GetIdOfPart(layout) }),
            new P.TextStyles(new P.TitleStyle(), new P.BodyStyle(), new P.OtherStyle()));
        // Reuse a complete standards-compliant theme rather than omitting mandatory style lists.
        using (var stream = new MemoryStream())
        {
            using (var workbook = new XLWorkbook()) { workbook.AddWorksheet("Theme").Cell(1, 1).Value = "Theme"; workbook.SaveAs(stream); }
            stream.Position = 0; using var workbookDocument = SpreadsheetDocument.Open(stream, false);
            var theme = master.AddNewPart<ThemePart>();
            theme.Theme = (D.Theme)workbookDocument.WorkbookPart!.ThemePart!.Theme.CloneNode(true);
            foreach (var font in theme.Theme.Descendants<D.LatinFont>()) font.Typeface = "Calibri";
            foreach (var font in theme.Theme.Descendants<D.EastAsianFont>()) font.Typeface = "Microsoft YaHei";
            theme.Theme.Save();
        }
        var slideIds = new P.SlideIdList();
        var number = 0;
        foreach (var item in spec.Slides)
        {
            cancellation.ThrowIfCancellationRequested(); OfficeJson.Text(item.Title, 60);
            if (item.Title.Length == 0) throw new InvalidDataException("幻灯片需要标题。");
            if (item.Paragraphs is { } paragraphs && (paragraphs.Length > 7 || paragraphs.Any(p => p is null || p.Length > 180) || paragraphs.Sum(p => p.Length) > 650))
                throw new InvalidDataException("幻灯片内容过密，请拆成多页。");
            if (item.Rows is not null)
            {
                OfficeJson.Rows(item.Rows, 5);
                if (item.Rows.Length > 8 || item.Rows.Any(r => r.Any(c => c.Length > 50)) || item.Paragraphs is { Length: > 0 })
                    throw new InvalidDataException("表格幻灯片最多8行5列，单元格50字；不要同时放长正文。");
            }
            var part = presentation.AddNewPart<SlidePart>(); part.AddPart(layout);
            var tree = Tree();
            tree.Append(TextBox(2, "Title", 650000, 400000, 10800000, 1000000, [item.Title], 3200, true));
            if (item.Paragraphs is { Length: > 0 }) tree.Append(TextBox(3, "Body", 650000, 1650000, 10800000, 4400000, item.Paragraphs, 2200, false));
            if (item.Rows is { } rows) tree.Append(Table(rows));
            tree.Append(TextBox(4, "Page", 10800000, 6400000, 700000, 300000, [(++number).ToString()], 1100, false));
            part.Slide = new P.Slide(new P.CommonSlideData(new P.Background(new P.BackgroundProperties(new D.SolidFill(new D.RgbColorModelHex { Val = "FFFFFF" }), new D.EffectList())), tree),
                new P.ColorMapOverride(new D.MasterColorMapping()));
            if (item.Notes is { } notes)
            {
                OfficeJson.Text(notes, 4000);
                var notesPart = part.AddNewPart<NotesSlidePart>(); notesPart.AddPart(part);
                var notesTree = Tree(); var noteShape = TextBox(2, "Notes", 0, 0, 6000000, 4000000, [notes], 1200, false);
                noteShape.NonVisualShapeProperties!.ApplicationNonVisualDrawingProperties!.Append(new P.PlaceholderShape { Type = P.PlaceholderValues.Body, Index = 1 });
                notesTree.Append(noteShape);
                notesPart.NotesSlide = new P.NotesSlide(new P.CommonSlideData(notesTree), new P.ColorMapOverride(new D.MasterColorMapping()));
                notesPart.NotesSlide.Save();
            }
            part.Slide.Save(); slideIds.Append(new P.SlideId { Id = (uint)(255 + number), RelationshipId = presentation.GetIdOfPart(part) });
        }
        presentation.Presentation.Append(new P.SlideMasterIdList(new P.SlideMasterId { Id = 2147483648U, RelationshipId = presentation.GetIdOfPart(master) }),
            slideIds, new P.SlideSize { Cx = 12192000, Cy = 6858000, Type = P.SlideSizeValues.Screen16x9 },
            new P.NotesSize { Cx = 6858000, Cy = 9144000 }, new P.DefaultTextStyle());
        presentation.Presentation.Save(); master.SlideMaster.Save(); layout.SlideLayout.Save();
    }
    private static P.ShapeTree Tree() => new(
        new P.NonVisualGroupShapeProperties(new P.NonVisualDrawingProperties { Id = 1, Name = "" }, new P.NonVisualGroupShapeDrawingProperties(), new P.ApplicationNonVisualDrawingProperties()),
        new P.GroupShapeProperties(new D.TransformGroup(new D.Offset { X = 0, Y = 0 }, new D.Extents { Cx = 0, Cy = 0 }, new D.ChildOffset { X = 0, Y = 0 }, new D.ChildExtents { Cx = 0, Cy = 0 })));
    private static D.Paragraph Para(string text, int size, bool bold) => new(
        new D.ParagraphProperties(new D.SpaceAfter(new D.SpacingPoints { Val = 1400 })),
        new D.Run(new D.RunProperties(new D.SolidFill(new D.RgbColorModelHex { Val = "202124" }), new D.LatinFont { Typeface = "Calibri" }, new D.EastAsianFont { Typeface = "Microsoft YaHei" }) { FontSize = size, Bold = bold, Language = "zh-CN" },
            new D.Text(text)), new D.EndParagraphRunProperties { FontSize = size, Language = "zh-CN" });
    private static P.Shape TextBox(uint id, string name, long x, long y, long w, long h, string[] texts, int size, bool bold) => new(
        new P.NonVisualShapeProperties(new P.NonVisualDrawingProperties { Id = id, Name = name }, new P.NonVisualShapeDrawingProperties { TextBox = true }, new P.ApplicationNonVisualDrawingProperties()),
        new P.ShapeProperties(new D.Transform2D(new D.Offset { X = x, Y = y }, new D.Extents { Cx = w, Cy = h }),
            new D.PresetGeometry(new D.AdjustValueList()) { Preset = D.ShapeTypeValues.Rectangle }, new D.NoFill()),
        new P.TextBody(new OpenXmlElement[] { new D.BodyProperties { Wrap = D.TextWrappingValues.Square, LeftInset = 0, RightInset = 0, TopInset = 0, BottomInset = 0 },
            new D.ListStyle() }.Concat(texts.Select(t => Para(t, size, bold)))));
    private static P.GraphicFrame Table(string[][] rows)
    {
        var width = 10800000 / rows[0].Length;
        var table = new D.Table(new D.TableProperties { FirstRow = true, BandRow = true },
            new D.TableGrid(rows[0].Select(_ => new D.GridColumn { Width = width })));
        for (var index = 0; index < rows.Length; index++)
        {
            var row = new D.TableRow { Height = 470000 };
            foreach (var text in rows[index])
                row.Append(new D.TableCell(new D.TextBody(new D.BodyProperties(), new D.ListStyle(), Para(text, 1600, index == 0)),
                    new D.TableCellProperties(new D.SolidFill(new D.RgbColorModelHex { Val = index == 0 ? "E5E7EB" : index % 2 == 0 ? "F5F6F8" : "FFFFFF" }))
                    { LeftMargin = 100000, RightMargin = 100000, TopMargin = 70000, BottomMargin = 70000 }));
            table.Append(row);
        }
        return new P.GraphicFrame(new P.NonVisualGraphicFrameProperties(new P.NonVisualDrawingProperties { Id = 3, Name = "Table" },
                new P.NonVisualGraphicFrameDrawingProperties(), new P.ApplicationNonVisualDrawingProperties()),
            new P.Transform(new D.Offset { X = 650000, Y = 1650000 }, new D.Extents { Cx = 10800000, Cy = 4400000 }),
            new D.Graphic(new D.GraphicData(table) { Uri = "http://schemas.openxmlformats.org/drawingml/2006/table" }));
    }
    internal static string[] Read(string path)
    {
        using var document = PresentationDocument.Open(path, false); var part = document.PresentationPart!;
        return part.Presentation.SlideIdList!.Elements<P.SlideId>().SelectMany((id, index) =>
        {
            var slide = (SlidePart)part.GetPartById(id.RelationshipId!);
            return new[] { "幻灯片 " + (index + 1) }.Concat(slide.Slide.Descendants<D.Paragraph>().Select(p => p.InnerText))
                .Concat(slide.NotesSlidePart?.NotesSlide.Descendants<D.Paragraph>().Select(p => "备注：" + p.InnerText) ?? []);
        }).ToArray();
    }
    internal static void Edit(string path, OfficeEdits edits, CancellationToken cancellation)
    {
        if (edits.Sheets is not null || edits.Replace is not { Length: > 0 and <= 30 }) throw new InvalidDataException("PPT修改需要replace。");
        using var document = PresentationDocument.Open(path, true);
        var parts = document.PresentationPart!.SlideParts.ToArray();
        foreach (var edit in edits.Replace)
        {
            cancellation.ThrowIfCancellationRequested(); OfficeJson.Text(edit.OldText, 600); OfficeJson.Text(edit.NewText, 600);
            if (edit.OldText.Length == 0) throw new InvalidDataException("原文不能为空。");
            var targets = parts.SelectMany(p => p.Slide.Descendants<D.Paragraph>()).Where(p => p.InnerText.Contains(edit.OldText, StringComparison.Ordinal)).ToArray();
            if (targets.Length != 1 || targets[0].InnerText.Split(edit.OldText, StringSplitOptions.None).Length != 2)
                throw new InvalidDataException("原文必须唯一匹配一个幻灯片段落。");
            var nodes = targets[0].Descendants<D.Text>().ToArray();
            TextReplacement.Apply(nodes.Select(n => n.Text).ToArray(), edit, values => { for (var i = 0; i < nodes.Length; i++) nodes[i].Text = values[i]; });
        }
        foreach (var part in parts) part.Slide.Save();
    }
}

using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using W = DocumentFormat.OpenXml.Wordprocessing;

namespace Aurora.Work;

internal static class WordFile
{
    internal static void Create(string path, OfficeSpec spec, CancellationToken cancellation)
    {
        if (spec.Sheets is not null || spec.Slides is not null || spec.Blocks is not { Length: > 0 and <= 150 })
            throw new InvalidDataException("Word需要blocks，不能混入sheets/slides。");
        using var doc = WordprocessingDocument.Create(path, WordprocessingDocumentType.Document);
        var main = doc.AddMainDocumentPart(); main.Document = new W.Document(new W.Body());
        var styles = main.AddNewPart<StyleDefinitionsPart>();
        styles.Styles = new W.Styles(
            new W.DocDefaults(new W.RunPropertiesDefault(new W.RunPropertiesBaseStyle(
                new W.RunFonts { Ascii = "Calibri", HighAnsi = "Calibri", EastAsia = "Microsoft YaHei" }, new W.FontSize { Val = "22" })),
                new W.ParagraphPropertiesDefault(new W.ParagraphPropertiesBaseStyle(new W.SpacingBetweenLines { After = "160", Line = "300", LineRule = W.LineSpacingRuleValues.Auto }))),
            Style("Title", 40, true), Style("Heading1", 30, true), Style("Normal", 22, false));
        var body = main.Document.Body!; body.Append(Paragraph(spec.Title, "Title"));
        foreach (var block in spec.Blocks)
        {
            cancellation.ThrowIfCancellationRequested();
            switch (block.Kind)
            {
                case "paragraph": case "heading": case "bullet":
                    OfficeJson.Text(block.Text);
                    body.Append(Paragraph((block.Kind == "bullet" ? "• " : "") + block.Text, block.Kind == "heading" ? "Heading1" : "Normal")); break;
                case "page_break": body.Append(new W.Paragraph(new W.Run(new W.Break { Type = W.BreakValues.Page }))); break;
                case "table":
                    if (block.Rows is null) throw new InvalidDataException("表格需要rows。");
                    OfficeJson.Rows(block.Rows);
                    var table = new W.Table(new W.TableProperties(
                        new W.TableWidth { Width = "5000", Type = W.TableWidthUnitValues.Pct },
                        new W.TableBorders(new W.TopBorder { Val = W.BorderValues.Single, Size = 4, Color = "D9D9D9" },
                            new W.LeftBorder { Val = W.BorderValues.Single, Size = 4, Color = "D9D9D9" },
                            new W.BottomBorder { Val = W.BorderValues.Single, Size = 4, Color = "D9D9D9" },
                            new W.RightBorder { Val = W.BorderValues.Single, Size = 4, Color = "D9D9D9" },
                            new W.InsideHorizontalBorder { Val = W.BorderValues.Single, Size = 4, Color = "D9D9D9" },
                            new W.InsideVerticalBorder { Val = W.BorderValues.Single, Size = 4, Color = "D9D9D9" }),
                        new W.TableCellMarginDefault(new W.TopMargin { Width = "100", Type = W.TableWidthUnitValues.Dxa },
                            new W.TableCellLeftMargin { Width = 120, Type = W.TableWidthValues.Dxa }, new W.BottomMargin { Width = "100", Type = W.TableWidthUnitValues.Dxa }, new W.TableCellRightMargin { Width = 120, Type = W.TableWidthValues.Dxa })));
                    table.Append(new W.TableGrid(block.Rows[0].Select(_ => new W.GridColumn { Width = (9000 / block.Rows[0].Length).ToString() })));
                    for (var i = 0; i < block.Rows.Length; i++)
                    {
                        var row = new W.TableRow(); if (i == 0) row.Append(new W.TableRowProperties(new W.TableHeader()));
                        foreach (var cell in block.Rows[i])
                            row.Append(new W.TableCell(new W.TableCellProperties(
                                new W.TableCellWidth { Width = (5000 / block.Rows[0].Length).ToString(), Type = W.TableWidthUnitValues.Pct },
                                new W.Shading { Val = W.ShadingPatternValues.Clear, Fill = i == 0 ? "E5E7EB" : i % 2 == 0 ? "F5F6F8" : "FFFFFF" },
                                new W.TableCellVerticalAlignment { Val = W.TableVerticalAlignmentValues.Center }), Paragraph(cell, "Normal")));
                        table.Append(row);
                    }
                    body.Append(table, new W.Paragraph()); break;
                default: throw new InvalidDataException("未知Word块类型。");
            }
        }
        body.Append(new W.SectionProperties(new W.PageSize { Width = 11906, Height = 16838 },
            new W.PageMargin { Top = 1134, Bottom = 1134, Left = 1134, Right = 1134, Header = 567, Footer = 567, Gutter = 0 }));
        main.Document.Save();
    }
    private static W.Style Style(string id, int size, bool bold) => new(new W.StyleName { Val = id },
        new W.StyleParagraphProperties(new W.KeepNext { Val = bold }, new W.SpacingBetweenLines { Before = id == "Heading1" ? "240" : "0", After = "160" }),
        new W.StyleRunProperties(new W.Bold { Val = bold }, new W.Color { Val = "000000" }, new W.FontSize { Val = size.ToString() }))
    { Type = W.StyleValues.Paragraph, StyleId = id, Default = id == "Normal" };
    private static W.Paragraph Paragraph(string text, string style) => new(new W.ParagraphProperties(new W.ParagraphStyleId { Val = style }),
        new W.Run(new W.Text(text) { Space = SpaceProcessingModeValues.Preserve }));
    internal static string[] Read(string path)
    {
        using var doc = WordprocessingDocument.Open(path, false);
        return doc.MainDocumentPart?.Document.Body?.Descendants<W.Paragraph>().Select(p => p.InnerText).Where(t => t.Length != 0).ToArray() ?? [];
    }
    internal static void Edit(string path, OfficeEdits edits, CancellationToken cancellation)
    {
        if (edits.Sheets is not null || edits.Replace is not { Length: > 0 and <= 30 }) throw new InvalidDataException("Word修改需要replace。");
        using var doc = WordprocessingDocument.Open(path, true);
        foreach (var edit in edits.Replace)
        {
            cancellation.ThrowIfCancellationRequested(); OfficeJson.Text(edit.OldText); OfficeJson.Text(edit.NewText);
            if (edit.OldText.Length == 0) throw new InvalidDataException("原文不能为空。");
            var targets = doc.MainDocumentPart!.Document.Descendants<W.Paragraph>()
                .Where(p => p.InnerText.Contains(edit.OldText, StringComparison.Ordinal)).ToArray();
            if (targets.Length != 1 || targets[0].InnerText.Split(edit.OldText, StringSplitOptions.None).Length != 2 ||
                targets[0].Descendants<W.FieldChar>().Any() || targets[0].Descendants<W.Drawing>().Any())
                throw new InvalidDataException("原文必须唯一匹配一个无域/图片的段落。");
            var nodes = targets[0].Descendants<W.Text>().ToArray();
            TextReplacement.Apply(nodes.Select(n => n.Text).ToArray(), edit, values => { for (var i = 0; i < nodes.Length; i++) { nodes[i].Text = values[i]; nodes[i].Space = SpaceProcessingModeValues.Preserve; } });
        }
        doc.MainDocumentPart!.Document.Save();
    }
}

internal static class TextReplacement
{
    // Retain untouched runs and their styles, including text split across multiple runs.
    internal static void Apply(string[] parts, TextEdit edit, Action<string[]> publish)
    {
        var text = string.Concat(parts); var start = text.IndexOf(edit.OldText, StringComparison.Ordinal); var end = start + edit.OldText.Length;
        if (start < 0) throw new InvalidDataException("原文未匹配文本节点。");
        var offset = 0; var inserted = false;
        for (var i = 0; i < parts.Length; i++)
        {
            var original = parts[i]; var next = offset + original.Length;
            if (next > start && offset < end)
            {
                var before = Math.Max(0, start - offset); var after = Math.Clamp(end - offset, 0, original.Length);
                parts[i] = original[..before] + (inserted ? "" : edit.NewText) + original[after..]; inserted = true;
            }
            offset = next;
        }
        publish(parts);
    }
}

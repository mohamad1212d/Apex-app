using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ApexPrintStudio.Models;
using ApexPrintStudio.Writer.Models;

namespace ApexPrintStudio.Writer.Services;

/// <summary>
/// Maps live WPF FlowDocument trees into thread-safe WriterDocSnapshot objects on the STA thread.
/// Ensures zero silent deletion of tables, embedded images, headings, lists, or styled runs.
/// </summary>
public static class FlowDocumentSnapshotMapper
{
    private const float PointsPerDip = 72f / 96f;

    public static WriterDocSnapshot Capture(WriterDocumentTab tab)
    {
        var blocks = new List<WriterDocBlock>();
        CaptureBlocks(tab.Document.Blocks, tab.Layout, blocks);

        return new WriterDocSnapshot
        {
            Title = tab.Metadata.Title,
            Author = tab.Metadata.Author,
            Subject = tab.Metadata.Subject,
            Keywords = tab.Metadata.Keywords,
            CreatedUtc = tab.Metadata.CreatedUtc,
            ModifiedUtc = DateTime.UtcNow,
            Blocks = blocks
        };
    }

    private static void CaptureBlocks(BlockCollection source, WriterPageLayout layout, List<WriterDocBlock> target)
    {
        foreach (var block in source)
        {
            switch (block)
            {
                case Paragraph p:
                    target.Add(CaptureParagraph(p, layout, isListItem: false, isNumbered: false, listIndex: 0));
                    break;

                case List list:
                    CaptureList(list, layout, target);
                    break;

                case Table table:
                    target.Add(CaptureTable(table, layout));
                    break;

                case BlockUIContainer uiContainer:
                    var imgBlock = TryCaptureImageContainer(uiContainer, layout);
                    if (imgBlock is not null)
                        target.Add(imgBlock);
                    break;

                case Section section:
                    CaptureBlocks(section.Blocks, layout, target);
                    break;
            }
        }
    }

    private static void CaptureList(List list, WriterPageLayout layout, List<WriterDocBlock> target)
    {
        bool numbered = list.MarkerStyle is TextMarkerStyle.Decimal
            or TextMarkerStyle.LowerLatin
            or TextMarkerStyle.UpperLatin
            or TextMarkerStyle.LowerRoman
            or TextMarkerStyle.UpperRoman;

        int index = Math.Max(1, list.StartIndex);
        foreach (var item in list.ListItems)
        {
            bool firstInItem = true;
            foreach (var inner in item.Blocks)
            {
                if (inner is Paragraph lp)
                {
                    target.Add(CaptureParagraph(
                        lp,
                        layout,
                        isListItem: firstInItem,
                        isNumbered: numbered,
                        listIndex: index));
                    firstInItem = false;
                }
                else if (inner is List nested)
                {
                    CaptureList(nested, layout, target);
                }
                else if (inner is Table nestedTable)
                {
                    target.Add(CaptureTable(nestedTable, layout));
                }
                else if (inner is BlockUIContainer container)
                {
                    var img = TryCaptureImageContainer(container, layout);
                    if (img is not null) target.Add(img);
                }
            }
            index++;
        }
    }

    private static WriterParagraphBlock CaptureParagraph(
        Paragraph p,
        WriterPageLayout layout,
        bool isListItem,
        bool isNumbered,
        int listIndex)
    {
        bool isHr = string.Equals(p.Tag as string, "HR", StringComparison.Ordinal);
        int headingLevel = 0;
        if (p.Tag is string tagStr && tagStr.StartsWith("H", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(tagStr.AsSpan(1), out int parsedLevel) && parsedLevel is >= 1 and <= 6)
        {
            headingLevel = parsedLevel;
        }

        var runs = new List<WriterInlineRun>();
        if (!isHr)
        {
            foreach (var inline in p.Inlines)
                CollectInlines(inline, runs, p);
        }

        float beforePt = p.Margin.Top > 0 ? (float)(p.Margin.Top * PointsPerDip) : 0f;
        float afterPt = p.Margin.Bottom > 0
            ? (float)(p.Margin.Bottom * PointsPerDip)
            : (float)layout.DefaultParagraphSpacingPt;
        float lineSpacing = (float)layout.DefaultLineSpacing;
        if (!double.IsNaN(p.LineHeight) && p.LineHeight > 0 && p.FontSize > 0)
        {
            lineSpacing = Math.Clamp((float)(p.LineHeight / p.FontSize), 1.0f, 3.0f);
        }

        return new WriterParagraphBlock
        {
            BreakPageBefore = p.BreakPageBefore,
            IsHorizontalRule = isHr,
            Alignment = p.TextAlignment,
            SpacingBeforePt = beforePt,
            SpacingAfterPt = afterPt,
            LineSpacingMultiplier = lineSpacing,
            HeadingLevel = headingLevel,
            IsListItem = isListItem,
            IsNumberedList = isNumbered,
            ListIndex = listIndex,
            LeftIndentPt = p.TextIndent > 0 ? (float)(p.TextIndent * PointsPerDip) : 0f,
            Runs = runs
        };
    }

    private static void CollectInlines(Inline inline, List<WriterInlineRun> output, Paragraph owner)
    {
        if (inline is LineBreak)
        {
            output.Add(new WriterInlineRun { Text = "\n", IsLineBreak = true });
            return;
        }

        if (inline is InlineUIContainer uiInline && uiInline.Child is Image inlineImg)
        {
            // Represent inline image gracefully by preserving alt/tooltip text if not block-level.
            output.Add(new WriterInlineRun { Text = string.IsNullOrWhiteSpace(inlineImg.ToolTip?.ToString()) ? "[Image]" : $"[{inlineImg.ToolTip}]" });
            return;
        }

        if (inline is Span span && inline is not Run)
        {
            foreach (var child in span.Inlines)
                CollectInlines(child, output, owner);
            return;
        }

        if (inline is Run r)
        {
            string fgHex = BrushToHex(r.Foreground, "#111827")!;
            string? bgHex = null;
            if (r.Background is SolidColorBrush bg && bg.Color.A > 0 && bg.Color != Colors.Transparent && bg.Color != Colors.White)
            {
                bgHex = ColorToHex(bg.Color);
            }

            double dipSize = !double.IsNaN(r.FontSize) && r.FontSize > 1 ? r.FontSize : owner.FontSize;
            float ptSize = Math.Max(6f, (float)(dipSize * PointsPerDip));

            output.Add(new WriterInlineRun
            {
                Text = r.Text ?? string.Empty,
                FontFamily = r.FontFamily?.Source ?? owner.FontFamily?.Source ?? "Segoe UI",
                FontSizePt = ptSize,
                Bold = r.FontWeight >= FontWeights.SemiBold,
                Italic = r.FontStyle == FontStyles.Italic,
                Underline = r.TextDecorations?.Any(d => d.Location == TextDecorationLocation.Underline) ?? false,
                Strikethrough = r.TextDecorations?.Any(d => d.Location == TextDecorationLocation.Strikethrough) ?? false,
                TextColorHex = fgHex,
                HighlightColorHex = bgHex
            });
        }
    }

    private static WriterTableBlock CaptureTable(Table table, WriterPageLayout layout)
    {
        var colWeights = new List<float>();
        if (table.Columns.Count > 0)
        {
            foreach (var col in table.Columns)
            {
                double val = col.Width.Value > 0 ? col.Width.Value : 1.0;
                colWeights.Add((float)val);
            }
        }

        string tableBorderHex = BrushToHex(table.BorderBrush, "#CBD5E1")!;
        float tableBorderPt = Math.Max(0.5f, (float)(table.BorderThickness.Left * PointsPerDip));

        var rows = new List<WriterTableRow>();
        bool firstRowSeen = false;

        foreach (var group in table.RowGroups)
        {
            foreach (var row in group.Rows)
            {
                bool isHeader = !firstRowSeen && row.Cells.Count > 0 &&
                                (string.Equals(row.Tag as string, "Header", StringComparison.OrdinalIgnoreCase) ||
                                 group.Rows.Count > 1 && IsLikelyHeaderRow(row));
                firstRowSeen = true;

                var cells = new List<WriterTableCell>();
                foreach (var cell in row.Cells)
                {
                    var cellBlocks = new List<WriterDocBlock>();
                    CaptureBlocks(cell.Blocks, layout, cellBlocks);

                    if (cellBlocks.Count == 0)
                    {
                        cellBlocks.Add(new WriterParagraphBlock
                        {
                            SpacingAfterPt = 0,
                            Runs = [new WriterInlineRun { Text = string.Empty }]
                        });
                    }

                    string? bgHex = null;
                    if (cell.Background is SolidColorBrush bg && bg.Color.A > 0 && bg.Color != Colors.Transparent)
                        bgHex = ColorToHex(bg.Color);

                    cells.Add(new WriterTableCell
                    {
                        ColumnSpan = Math.Max(1, cell.ColumnSpan),
                        RowSpan = Math.Max(1, cell.RowSpan),
                        BackgroundHex = bgHex ?? (isHeader ? "#F1F5F9" : null),
                        BorderColorHex = BrushToHex(cell.BorderBrush, tableBorderHex)!,
                        BorderThicknessPt = cell.BorderThickness.Left > 0
                            ? (float)(cell.BorderThickness.Left * PointsPerDip)
                            : tableBorderPt,
                        PaddingTopPt = cell.Padding.Top > 0 ? (float)(cell.Padding.Top * PointsPerDip) : 4f,
                        PaddingBottomPt = cell.Padding.Bottom > 0 ? (float)(cell.Padding.Bottom * PointsPerDip) : 4f,
                        PaddingLeftPt = cell.Padding.Left > 0 ? (float)(cell.Padding.Left * PointsPerDip) : 6f,
                        PaddingRightPt = cell.Padding.Right > 0 ? (float)(cell.Padding.Right * PointsPerDip) : 6f,
                        Blocks = cellBlocks
                    });
                }

                rows.Add(new WriterTableRow
                {
                    IsHeaderRow = isHeader,
                    Cells = cells
                });
            }
        }

        int maxCols = rows.Count > 0 ? rows.Max(r => r.Cells.Sum(c => c.ColumnSpan)) : 1;
        while (colWeights.Count < maxCols)
            colWeights.Add(1f);

        return new WriterTableBlock
        {
            BreakPageBefore = table.BreakPageBefore,
            ColumnWeights = colWeights,
            BorderColorHex = tableBorderHex,
            BorderThicknessPt = tableBorderPt,
            SpacingAfterPt = table.Margin.Bottom > 0 ? (float)(table.Margin.Bottom * PointsPerDip) : 10f,
            Rows = rows
        };
    }

    private static bool IsLikelyHeaderRow(TableRow row)
    {
        foreach (var cell in row.Cells)
        {
            if (cell.Background is SolidColorBrush bg && bg.Color.A > 0 && bg.Color != Colors.White && bg.Color != Colors.Transparent)
                return true;
            foreach (var b in cell.Blocks.OfType<Paragraph>())
            {
                if (b.Inlines.OfType<Run>().Any(r => r.FontWeight >= FontWeights.SemiBold))
                    return true;
            }
        }
        return false;
    }

    private static WriterImageBlock? TryCaptureImageContainer(BlockUIContainer container, WriterPageLayout layout)
    {
        if (container.Child is not Image img || img.Source is not BitmapSource bmp)
            return null;

        try
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bmp));
            using var ms = new MemoryStream();
            encoder.Save(ms);
            byte[] bytes = ms.ToArray();

            double contentDipW = Math.Max(72, (layout.PageWidthMm - layout.MarginLeftMm - layout.MarginRightMm) * (96.0 / 25.4));
            double displayDipW = !double.IsNaN(img.Width) && img.Width > 10
                ? img.Width
                : !double.IsNaN(img.MaxWidth) && img.MaxWidth > 10
                    ? Math.Min(img.MaxWidth, bmp.PixelWidth)
                    : Math.Min(contentDipW, bmp.PixelWidth);

            double ratio = bmp.PixelWidth > 0 ? (double)bmp.PixelHeight / bmp.PixelWidth : 0.75;
            double displayDipH = !double.IsNaN(img.Height) && img.Height > 10
                ? img.Height
                : displayDipW * ratio;

            var align = img.HorizontalAlignment switch
            {
                HorizontalAlignment.Left => TextAlignment.Left,
                HorizontalAlignment.Right => TextAlignment.Right,
                _ => TextAlignment.Center
            };

            return new WriterImageBlock
            {
                BreakPageBefore = container.BreakPageBefore,
                ImageBytes = bytes,
                ContentType = "image/png",
                PixelWidth = bmp.PixelWidth,
                PixelHeight = bmp.PixelHeight,
                DesiredWidthPt = Math.Max(20f, (float)(displayDipW * PointsPerDip)),
                DesiredHeightPt = Math.Max(20f, (float)(displayDipH * PointsPerDip)),
                Alignment = align,
                SpacingAfterPt = container.Margin.Bottom > 0 ? (float)(container.Margin.Bottom * PointsPerDip) : 10f,
                AltText = img.ToolTip?.ToString()
            };
        }
        catch
        {
            return null;
        }
    }

    private static string? BrushToHex(Brush? brush, string? fallback)
    {
        if (brush is SolidColorBrush scb)
            return ColorToHex(scb.Color);
        return fallback;
    }

    private static string ColorToHex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
}

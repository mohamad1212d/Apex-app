using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Windows;
using ApexPrintStudio.Models;
using ApexPrintStudio.Writer.Models;
using SkiaSharp;

namespace ApexPrintStudio.Writer.Services;

public sealed record PdfExportResult(bool Succeeded, string Message, int PageCount, string? OutputPath);

/// <summary>
/// Real, selectable-text, multi-page vector PDF exporter using SkiaSharp SKDocument.CreatePdf.
/// Supports paragraphs, headings, inline rich formatting, bulleted/numbered lists, horizontal rules,
/// page breaks, multi-page vector tables (with repeated header rows), embedded images,
/// headers, footers, dynamic Page X of Y numbering, and PDF document metadata.
/// </summary>
public sealed class PdfExportService
{
    private const float PointsPerMm = 72f / 25.4f;
    private static readonly ConcurrentDictionary<(string Family, bool Bold, bool Italic), SKTypeface> TypefaceCache = new();

    public async Task<PdfExportResult> ExportToPdfAsync(
        WriterDocumentTab tab,
        string outputPath,
        IProgress<(int CurrentPage, int TotalPages, string Status)> progress,
        CancellationToken cancellationToken)
    {
        WriterDocSnapshot? snapshot = null;
        WriterPageLayout layout = tab.Layout.Clone();

        await Application.Current.Dispatcher.InvokeAsync(() =>
        {
            snapshot = FlowDocumentSnapshotMapper.Capture(tab);
        });

        if (snapshot is null)
            return new PdfExportResult(false, "Unable to snapshot document for PDF export.", 0, null);

        return await Task.Run(() => RenderSnapshotToPdf(snapshot, layout, outputPath, progress, cancellationToken), cancellationToken);
    }

    public static void OpenInDefaultViewer(string pdfPath)
    {
        if (!File.Exists(pdfPath)) return;
        Process.Start(new ProcessStartInfo(pdfPath) { UseShellExecute = true });
    }

    private static PdfExportResult RenderSnapshotToPdf(
        WriterDocSnapshot snapshot,
        WriterPageLayout layout,
        string outputPath,
        IProgress<(int CurrentPage, int TotalPages, string Status)> progress,
        CancellationToken cancellationToken)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            progress.Report((0, 1, "Paginating document…"));

            float pageW = (float)(layout.PageWidthMm * PointsPerMm);
            float pageH = (float)(layout.PageHeightMm * PointsPerMm);
            float mLeft = (float)(layout.MarginLeftMm * PointsPerMm);
            float mRight = (float)(layout.MarginRightMm * PointsPerMm);
            float mTop = (float)(layout.MarginTopMm * PointsPerMm);
            float mBottom = (float)(layout.MarginBottomMm * PointsPerMm);
            float contentW = Math.Max(72f, pageW - mLeft - mRight);

            float headerSpace = string.IsNullOrWhiteSpace(layout.HeaderText) ? 0f : 18f;
            float footerSpace = (!string.IsNullOrWhiteSpace(layout.FooterText) || layout.ShowPageNumbers) ? 22f : 0f;
            float usableTop = mTop + headerSpace;
            float usableBottom = Math.Max(usableTop + 60f, pageH - mBottom - footerSpace);
            float maxContentH = usableBottom - usableTop;

            var pages = PaginateSnapshot(snapshot.Blocks, contentW, usableTop, usableBottom, maxContentH, (float)layout.DefaultLineSpacing);
            int totalPages = Math.Max(1, pages.Count);

            var metadata = new SKDocumentPdfMetadata
            {
                Title = snapshot.Title,
                Author = snapshot.Author,
                Subject = snapshot.Subject,
                Keywords = snapshot.Keywords,
                Creator = "Apex Print Studio — Apex Writer",
                Producer = "SkiaSharp PDF Vector Engine",
                Creation = snapshot.CreatedUtc,
                Modified = DateTime.UtcNow,
                EncodingQuality = 92,
                RasterDpi = 300
            };

            var dir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrWhiteSpace(dir))
                Directory.CreateDirectory(dir);

            var tempPath = outputPath + ".tmp";
            using (var stream = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var pdfDoc = SKDocument.CreatePdf(stream, metadata))
            {
                if (pdfDoc is null)
                    return new PdfExportResult(false, "Failed to initialize SkiaSharp PDF document.", 0, null);

                for (int pageIdx = 0; pageIdx < totalPages; pageIdx++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    progress.Report((pageIdx + 1, totalPages, $"Rendering PDF page {pageIdx + 1} of {totalPages}…"));

                    using var canvas = pdfDoc.BeginPage(pageW, pageH);
                    canvas.Clear(SKColors.White);

                    // Header
                    if (!string.IsNullOrWhiteSpace(layout.HeaderText))
                    {
                        using var hFont = new SKFont(ResolveTypeface("Segoe UI", false, false), 8.5f);
                        using var hPaint = new SKPaint { Color = new SKColor(100, 116, 139), IsAntialias = true };
                        canvas.DrawText(layout.HeaderText, pageW / 2f, mTop + 6f, SKTextAlign.Center, hFont, hPaint);

                        using var hLine = new SKPaint { Color = new SKColor(226, 232, 240), StrokeWidth = 0.5f };
                        canvas.DrawLine(mLeft, mTop + 11f, mLeft + contentW, mTop + 11f, hLine);
                    }

                    // Body drawables clipped safely inside margin box
                    canvas.Save();
                    canvas.ClipRect(new SKRect(mLeft - 2f, usableTop - 2f, mLeft + contentW + 2f, usableBottom + 2f));

                    foreach (var drawable in pages[pageIdx])
                    {
                        switch (drawable)
                        {
                            case LineDrawable line:
                                DrawLine(canvas, line, mLeft, contentW);
                                break;
                            case TableRowDrawable rowDraw:
                                DrawTableRow(canvas, rowDraw, mLeft);
                                break;
                            case ImageDrawable imgDraw:
                                DrawImage(canvas, imgDraw, mLeft, contentW);
                                break;
                        }
                    }

                    canvas.Restore();

                    // Footer & Page X of Y numbering
                    if (!string.IsNullOrWhiteSpace(layout.FooterText) || layout.ShowPageNumbers)
                    {
                        using var fLine = new SKPaint { Color = new SKColor(226, 232, 240), StrokeWidth = 0.5f };
                        canvas.DrawLine(mLeft, pageH - mBottom - 10f, mLeft + contentW, pageH - mBottom - 10f, fLine);

                        string footerText = !string.IsNullOrWhiteSpace(layout.FooterText) && layout.ShowPageNumbers
                            ? $"{layout.FooterText}  ·  Page {pageIdx + 1} of {totalPages}"
                            : layout.ShowPageNumbers
                                ? $"Page {pageIdx + 1} of {totalPages}"
                                : layout.FooterText;

                        using var fFont = new SKFont(ResolveTypeface("Segoe UI", false, false), 8.5f);
                        using var fPaint = new SKPaint { Color = new SKColor(100, 116, 139), IsAntialias = true };
                        canvas.DrawText(footerText, pageW / 2f, pageH - mBottom + 4f, SKTextAlign.Center, fFont, fPaint);
                    }

                    pdfDoc.EndPage();
                }

                pdfDoc.Close();
            }

            File.Move(tempPath, outputPath, overwrite: true);
            return new PdfExportResult(
                true,
                $"Exported {totalPages} PDF page{(totalPages == 1 ? "" : "s")} to {Path.GetFileName(outputPath)}.",
                totalPages,
                outputPath);
        }
        catch (OperationCanceledException)
        {
            return new PdfExportResult(false, "PDF export canceled.", 0, null);
        }
        catch (Exception ex)
        {
            return new PdfExportResult(false, $"PDF export failed: {ex.Message}", 0, null);
        }
    }

    private static List<List<PageDrawable>> PaginateSnapshot(
        List<WriterDocBlock> blocks,
        float contentW,
        float usableTop,
        float usableBottom,
        float maxContentH,
        float defaultLineSpacing)
    {
        var pages = new List<List<PageDrawable>>();
        var currentPage = new List<PageDrawable>();
        pages.Add(currentPage);
        float y = usableTop;

        void NewPage()
        {
            currentPage = [];
            pages.Add(currentPage);
            y = usableTop;
        }

        foreach (var block in blocks)
        {
            if (block.BreakPageBefore && currentPage.Count > 0)
                NewPage();

            switch (block)
            {
                case WriterParagraphBlock p:
                    if (p.IsHorizontalRule)
                    {
                        if (y + 14f > usableBottom && currentPage.Count > 0) NewPage();
                        currentPage.Add(new LineDrawable { Y = y + 6f, IsHorizontalRule = true });
                        y += 14f;
                        break;
                    }

                    y += p.SpacingBeforePt;
                    float indent = p.IsListItem ? 18f : p.LeftIndentPt;
                    float maxLineW = Math.Max(40f, contentW - indent);
                    var lines = WrapRuns(p.Runs, maxLineW, p.LineSpacingMultiplier > 0 ? p.LineSpacingMultiplier : defaultLineSpacing);

                    for (int i = 0; i < lines.Count; i++)
                    {
                        var line = lines[i];
                        if (y + line.Height > usableBottom && currentPage.Count > 0)
                            NewPage();

                        line.Y = y;
                        line.Indent = indent;
                        line.Alignment = p.Alignment;
                        line.IsLastLineOfParagraph = i == lines.Count - 1;
                        if (i == 0 && p.IsListItem)
                            line.ListPrefix = p.IsNumberedList ? $"{p.ListIndex}." : "•";

                        currentPage.Add(line);
                        y += line.Height;
                    }

                    y += p.SpacingAfterPt;
                    break;

                case WriterImageBlock imgBlock:
                    float drawW = imgBlock.DesiredWidthPt;
                    float drawH = imgBlock.DesiredHeightPt;
                    if (drawW <= 0 || drawH <= 0)
                    {
                        drawW = Math.Min(contentW, Math.Max(40f, imgBlock.PixelWidth * 0.75f));
                        float aspect = imgBlock.PixelWidth > 0 ? (float)imgBlock.PixelHeight / imgBlock.PixelWidth : 0.75f;
                        drawH = drawW * aspect;
                    }

                    // Always fit strictly within page margins while preserving aspect ratio.
                    if (drawW > contentW)
                    {
                        float s = contentW / drawW;
                        drawW *= s;
                        drawH *= s;
                    }
                    if (drawH > maxContentH)
                    {
                        float s = maxContentH / drawH;
                        drawW *= s;
                        drawH *= s;
                    }

                    if (y + drawH > usableBottom && currentPage.Count > 0)
                        NewPage();

                    currentPage.Add(new ImageDrawable
                    {
                        Y = y,
                        Width = drawW,
                        Height = drawH,
                        Alignment = imgBlock.Alignment,
                        Bytes = imgBlock.ImageBytes
                    });
                    y += drawH + imgBlock.SpacingAfterPt;
                    break;

                case WriterTableBlock table:
                    if (table.Rows.Count == 0) break;
                    var colWidths = ComputeColumnWidths(table, contentW);
                    TableRowDrawable? repeatedHeader = null;

                    for (int rIdx = 0; rIdx < table.Rows.Count; rIdx++)
                    {
                        var row = table.Rows[rIdx];
                        var rowDrawable = MeasureTableRow(row, colWidths, table, defaultLineSpacing);

                        if (rIdx == 0 && row.IsHeaderRow)
                            repeatedHeader = rowDrawable;

                        // Keep row intact on a page unless it exceeds an entire empty page height.
                        if (y + rowDrawable.Height > usableBottom && currentPage.Count > 0)
                        {
                            NewPage();
                            if (repeatedHeader is not null && rIdx > 0)
                            {
                                var headerClone = repeatedHeader.CloneAtY(y);
                                currentPage.Add(headerClone);
                                y += headerClone.Height;
                            }
                        }

                        var placedRow = rowDrawable.CloneAtY(y);
                        currentPage.Add(placedRow);
                        y += placedRow.Height;
                    }

                    y += table.SpacingAfterPt;
                    break;
            }
        }

        return pages;
    }

    private static float[] ComputeColumnWidths(WriterTableBlock table, float contentW)
    {
        int colCount = Math.Max(1, Math.Max(
            table.ColumnWeights.Count,
            table.Rows.Max(r => r.Cells.Sum(c => c.ColumnSpan))));

        var weights = new float[colCount];
        for (int i = 0; i < colCount; i++)
            weights[i] = i < table.ColumnWeights.Count && table.ColumnWeights[i] > 0 ? table.ColumnWeights[i] : 1f;

        float sum = weights.Sum();
        var widths = new float[colCount];
        for (int i = 0; i < colCount; i++)
            widths[i] = (weights[i] / sum) * contentW;

        return widths;
    }

    private static TableRowDrawable MeasureTableRow(
        WriterTableRow row,
        float[] colWidths,
        WriterTableBlock table,
        float defaultLineSpacing)
    {
        var measuredCells = new List<CellDrawable>();
        int colCursor = 0;
        float rowHeight = 18f;

        foreach (var cell in row.Cells)
        {
            if (colCursor >= colWidths.Length) break;
            int span = Math.Clamp(cell.ColumnSpan, 1, colWidths.Length - colCursor);
            float cellX = 0f;
            for (int i = 0; i < colCursor; i++) cellX += colWidths[i];
            float cellW = 0f;
            for (int i = 0; i < span; i++) cellW += colWidths[colCursor + i];

            float innerW = Math.Max(16f, cellW - cell.PaddingLeftPt - cell.PaddingRightPt);
            float cursorY = cell.PaddingTopPt;
            var cellLines = new List<LineDrawable>();
            var cellImages = new List<ImageDrawable>();

            foreach (var block in cell.Blocks)
            {
                if (block is WriterParagraphBlock p)
                {
                    var wrapped = WrapRuns(p.Runs, innerW, p.LineSpacingMultiplier > 0 ? p.LineSpacingMultiplier : defaultLineSpacing);
                    for (int i = 0; i < wrapped.Count; i++)
                    {
                        var l = wrapped[i];
                        l.Y = cursorY;
                        l.Alignment = p.Alignment;
                        l.IsLastLineOfParagraph = i == wrapped.Count - 1;
                        cellLines.Add(l);
                        cursorY += l.Height;
                    }
                    cursorY += Math.Min(6f, p.SpacingAfterPt);
                }
                else if (block is WriterImageBlock img)
                {
                    float w = Math.Min(innerW, Math.Max(16f, img.DesiredWidthPt));
                    float aspect = img.PixelWidth > 0 ? (float)img.PixelHeight / img.PixelWidth : 0.75f;
                    float h = Math.Min(220f, w * aspect);
                    cellImages.Add(new ImageDrawable
                    {
                        Y = cursorY,
                        Width = w,
                        Height = h,
                        Alignment = img.Alignment,
                        Bytes = img.ImageBytes
                    });
                    cursorY += h + 4f;
                }
            }

            float totalCellH = Math.Max(18f, cursorY + cell.PaddingBottomPt);
            if (totalCellH > rowHeight) rowHeight = totalCellH;

            measuredCells.Add(new CellDrawable
            {
                OffsetX = cellX,
                Width = cellW,
                PaddingLeft = cell.PaddingLeftPt,
                PaddingRight = cell.PaddingRightPt,
                BackgroundColor = ParseColor(cell.BackgroundHex, null),
                BorderColor = ParseColor(cell.BorderColorHex, ParseColor(table.BorderColorHex, new SKColor(203, 213, 225)))!.Value,
                BorderThickness = cell.BorderThicknessPt,
                Lines = cellLines,
                Images = cellImages
            });

            colCursor += span;
        }

        return new TableRowDrawable
        {
            Y = 0,
            Height = rowHeight,
            Cells = measuredCells
        };
    }

    private static void DrawTableRow(SKCanvas canvas, TableRowDrawable row, float tableLeftX)
    {
        foreach (var cell in row.Cells)
        {
            var rect = new SKRect(
                tableLeftX + cell.OffsetX,
                row.Y,
                tableLeftX + cell.OffsetX + cell.Width,
                row.Y + row.Height);

            if (cell.BackgroundColor.HasValue)
            {
                using var bgPaint = new SKPaint { Color = cell.BackgroundColor.Value, Style = SKPaintStyle.Fill };
                canvas.DrawRect(rect, bgPaint);
            }

            canvas.Save();
            canvas.ClipRect(rect);

            float innerX = rect.Left + cell.PaddingLeft;
            float innerW = Math.Max(10f, cell.Width - cell.PaddingLeft - cell.PaddingRight);

            foreach (var img in cell.Images)
            {
                var shifted = new ImageDrawable
                {
                    Y = row.Y + img.Y,
                    Width = img.Width,
                    Height = img.Height,
                    Alignment = img.Alignment,
                    Bytes = img.Bytes
                };
                DrawImage(canvas, shifted, innerX, innerW);
            }

            foreach (var line in cell.Lines)
            {
                var shifted = new LineDrawable
                {
                    Y = row.Y + line.Y,
                    Indent = 0,
                    Height = line.Height,
                    TotalWidth = line.TotalWidth,
                    MaxFontSize = line.MaxFontSize,
                    Alignment = line.Alignment,
                    IsLastLineOfParagraph = line.IsLastLineOfParagraph,
                    Segments = line.Segments
                };
                DrawLine(canvas, shifted, innerX, innerW);
            }

            canvas.Restore();

            using var borderPaint = new SKPaint
            {
                Color = cell.BorderColor,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = Math.Max(0.4f, cell.BorderThickness),
                IsAntialias = false
            };
            canvas.DrawRect(rect, borderPaint);
        }
    }

    private static void DrawImage(SKCanvas canvas, ImageDrawable imgDraw, float areaLeftX, float areaW)
    {
        try
        {
            using var image = SKImage.FromEncodedData(imgDraw.Bytes);
            if (image is null) return;

            float x = imgDraw.Alignment switch
            {
                TextAlignment.Left => areaLeftX,
                TextAlignment.Right => areaLeftX + (areaW - imgDraw.Width),
                _ => areaLeftX + (areaW - imgDraw.Width) / 2f
            };

            var dest = new SKRect(x, imgDraw.Y, x + imgDraw.Width, imgDraw.Y + imgDraw.Height);
            using var paint = new SKPaint { IsAntialias = true };
            canvas.DrawImage(image, dest, new SKSamplingOptions(SKCubicResampler.Mitchell), paint);
        }
        catch
        {
            // Render a subtle diagnostic box if embedded image bytes are invalid.
            var rect = new SKRect(areaLeftX, imgDraw.Y, areaLeftX + imgDraw.Width, imgDraw.Y + imgDraw.Height);
            using var errPaint = new SKPaint { Color = SKColors.LightGray, Style = SKPaintStyle.Stroke, StrokeWidth = 1f };
            canvas.DrawRect(rect, errPaint);
        }
    }

    private static List<LineDrawable> WrapRuns(List<WriterInlineRun> runs, float maxWidth, float lineSpacing)
    {
        var lines = new List<LineDrawable>();
        var currentSegments = new List<SegmentDrawable>();
        float cursorX = 0f;
        float maxFontSize = 11f;

        void Commit()
        {
            float lineHeight = Math.Max(13.5f, maxFontSize * lineSpacing * 1.15f);
            lines.Add(new LineDrawable
            {
                Segments = currentSegments,
                TotalWidth = cursorX,
                MaxFontSize = maxFontSize,
                Height = lineHeight
            });
            currentSegments = [];
            cursorX = 0f;
            maxFontSize = 11f;
        }

        foreach (var run in runs)
        {
            if (run.IsLineBreak)
            {
                Commit();
                continue;
            }

            var tf = ResolveTypeface(run.FontFamily, run.Bold, run.Italic);
            using var font = new SKFont(tf, run.FontSizePt);

            var pieces = run.Text.Split('\n');
            for (int pIdx = 0; pIdx < pieces.Length; pIdx++)
            {
                foreach (var token in SplitKeepingSpaces(pieces[pIdx]))
                {
                    float w = font.MeasureText(token);
                    if (cursorX + w > maxWidth && cursorX > 0 && !string.IsNullOrWhiteSpace(token))
                        Commit();

                    // Break very long single tokens so text never overflows cell/page margins.
                    if (w > maxWidth && token.Length > 4 && cursorX == 0)
                    {
                        var chunk = string.Empty;
                        foreach (char ch in token)
                        {
                            var candidate = chunk + ch;
                            if (font.MeasureText(candidate) > maxWidth && chunk.Length > 0)
                            {
                                currentSegments.Add(new SegmentDrawable { Text = chunk, Width = font.MeasureText(chunk), Style = run });
                                cursorX = font.MeasureText(chunk);
                                maxFontSize = Math.Max(maxFontSize, run.FontSizePt);
                                Commit();
                                chunk = ch.ToString();
                            }
                            else
                            {
                                chunk = candidate;
                            }
                        }
                        if (chunk.Length > 0)
                        {
                            float cw = font.MeasureText(chunk);
                            currentSegments.Add(new SegmentDrawable { Text = chunk, Width = cw, Style = run });
                            cursorX += cw;
                            maxFontSize = Math.Max(maxFontSize, run.FontSizePt);
                        }
                        continue;
                    }

                    currentSegments.Add(new SegmentDrawable { Text = token, Width = w, Style = run });
                    cursorX += w;
                    if (run.FontSizePt > maxFontSize) maxFontSize = run.FontSizePt;
                }

                if (pIdx < pieces.Length - 1) Commit();
            }
        }

        Commit();
        return lines;
    }

    private static void DrawLine(SKCanvas canvas, LineDrawable line, float marginLeft, float contentW)
    {
        if (line.IsHorizontalRule)
        {
            using var hrPaint = new SKPaint { Color = new SKColor(203, 213, 225), StrokeWidth = 1f, IsAntialias = true };
            canvas.DrawLine(marginLeft, line.Y, marginLeft + contentW, line.Y, hrPaint);
            return;
        }

        float baselineY = line.Y + line.MaxFontSize * 1.05f;
        float startX = marginLeft + line.Indent;
        float extraSpacePerGap = 0f;

        if (line.Alignment == TextAlignment.Center)
            startX += (contentW - line.Indent - line.TotalWidth) / 2f;
        else if (line.Alignment == TextAlignment.Right)
            startX += contentW - line.Indent - line.TotalWidth;
        else if (line.Alignment == TextAlignment.Justify && !line.IsLastLineOfParagraph)
        {
            int gaps = line.Segments.Count(s => string.IsNullOrWhiteSpace(s.Text));
            float slack = (contentW - line.Indent) - line.TotalWidth;
            if (gaps > 0 && slack > 0 && slack < 160f)
                extraSpacePerGap = slack / gaps;
        }

        if (!string.IsNullOrEmpty(line.ListPrefix))
        {
            using var pFont = new SKFont(ResolveTypeface("Segoe UI", false, false), 10.5f);
            using var pPaint = new SKPaint { Color = SKColors.Black, IsAntialias = true };
            canvas.DrawText(line.ListPrefix, marginLeft + 2f, baselineY, SKTextAlign.Left, pFont, pPaint);
        }

        float x = startX;
        foreach (var seg in line.Segments)
        {
            var s = seg.Style;
            var highlight = ParseColor(s.HighlightColorHex, null);
            if (highlight.HasValue)
            {
                using var bgPaint = new SKPaint { Color = highlight.Value, Style = SKPaintStyle.Fill };
                canvas.DrawRect(x, baselineY - s.FontSizePt * 0.92f, seg.Width, s.FontSizePt * 1.22f, bgPaint);
            }

            if (!string.IsNullOrEmpty(seg.Text))
            {
                var fg = ParseColor(s.TextColorHex, SKColors.Black)!.Value;
                var tf = ResolveTypeface(s.FontFamily, s.Bold, s.Italic);
                using var font = new SKFont(tf, s.FontSizePt);
                using var paint = new SKPaint { Color = fg, IsAntialias = true };

                canvas.DrawText(seg.Text, x, baselineY, SKTextAlign.Left, font, paint);

                if (s.Underline)
                {
                    using var uPaint = new SKPaint { Color = fg, StrokeWidth = Math.Max(0.6f, s.FontSizePt * 0.06f) };
                    canvas.DrawLine(x, baselineY + 1.5f, x + seg.Width, baselineY + 1.5f, uPaint);
                }

                if (s.Strikethrough)
                {
                    using var stPaint = new SKPaint { Color = fg, StrokeWidth = Math.Max(0.6f, s.FontSizePt * 0.06f) };
                    float midY = baselineY - s.FontSizePt * 0.30f;
                    canvas.DrawLine(x, midY, x + seg.Width, midY, stPaint);
                }
            }

            x += seg.Width;
            if (extraSpacePerGap > 0 && string.IsNullOrWhiteSpace(seg.Text))
                x += extraSpacePerGap;
        }
    }

    private static SKTypeface ResolveTypeface(string family, bool bold, bool italic)
    {
        var key = (family ?? string.Empty, bold, italic);
        return TypefaceCache.GetOrAdd(key, static k =>
        {
            var weight = k.Bold ? SKFontStyleWeight.Bold : SKFontStyleWeight.Normal;
            var slant = k.Italic ? SKFontStyleSlant.Italic : SKFontStyleSlant.Upright;
            var style = new SKFontStyle(weight, SKFontStyleWidth.Normal, slant);
            return SKTypeface.FromFamilyName(k.Family, style)
                ?? SKTypeface.FromFamilyName("Segoe UI", style)
                ?? SKTypeface.FromFamilyName("Arial", style)
                ?? SKTypeface.Default;
        });
    }

    private static SKColor? ParseColor(string? hex, SKColor? fallback)
    {
        if (string.IsNullOrWhiteSpace(hex)) return fallback;
        return SKColor.TryParse(hex, out var parsed) ? parsed : fallback;
    }

    private static IEnumerable<string> SplitKeepingSpaces(string input)
    {
        if (string.IsNullOrEmpty(input)) yield break;
        int start = 0;
        bool inSpace = char.IsWhiteSpace(input[0]);
        for (int i = 1; i < input.Length; i++)
        {
            bool curSpace = char.IsWhiteSpace(input[i]);
            if (curSpace != inSpace)
            {
                yield return input[start..i];
                start = i;
                inSpace = curSpace;
            }
        }
        yield return input[start..];
    }

    private abstract class PageDrawable { public float Y { get; set; } }

    private sealed class LineDrawable : PageDrawable
    {
        public bool IsHorizontalRule { get; init; }
        public float Indent { get; set; }
        public float Height { get; init; }
        public float TotalWidth { get; init; }
        public float MaxFontSize { get; init; } = 11f;
        public TextAlignment Alignment { get; set; }
        public bool IsLastLineOfParagraph { get; set; }
        public string? ListPrefix { get; set; }
        public List<SegmentDrawable> Segments { get; init; } = [];
    }

    private sealed class SegmentDrawable
    {
        public string Text { get; init; } = string.Empty;
        public float Width { get; init; }
        public WriterInlineRun Style { get; init; } = new();
    }

    private sealed class ImageDrawable : PageDrawable
    {
        public float Width { get; init; }
        public float Height { get; init; }
        public TextAlignment Alignment { get; init; }
        public byte[] Bytes { get; init; } = [];
    }

    private sealed class TableRowDrawable : PageDrawable
    {
        public float Height { get; init; }
        public List<CellDrawable> Cells { get; init; } = [];
        public TableRowDrawable CloneAtY(float newY) => new() { Y = newY, Height = Height, Cells = Cells };
    }

    private sealed class CellDrawable
    {
        public float OffsetX { get; init; }
        public float Width { get; init; }
        public float PaddingLeft { get; init; }
        public float PaddingRight { get; init; }
        public SKColor? BackgroundColor { get; init; }
        public SKColor BorderColor { get; init; }
        public float BorderThickness { get; init; }
        public List<LineDrawable> Lines { get; init; } = [];
        public List<ImageDrawable> Images { get; init; } = [];
    }
}

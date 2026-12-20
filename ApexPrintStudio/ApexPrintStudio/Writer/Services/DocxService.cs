using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ApexPrintStudio.Models;
using ApexPrintStudio.Writer.Models;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Wordprocessing;
using A = DocumentFormat.OpenXml.Drawing;
using DW = DocumentFormat.OpenXml.Drawing.Wordprocessing;
using PIC = DocumentFormat.OpenXml.Drawing.Pictures;
using Wp = DocumentFormat.OpenXml.Wordprocessing;
using FlowDoc = System.Windows.Documents.FlowDocument;
using WpfImage = System.Windows.Controls.Image;
using WpfParagraph = System.Windows.Documents.Paragraph;
using WpfRun = System.Windows.Documents.Run;
using WpfList = System.Windows.Documents.List;
using WpfListItem = System.Windows.Documents.ListItem;
using WpfTable = System.Windows.Documents.Table;
using WpfTableRow = System.Windows.Documents.TableRow;
using WpfTableCell = System.Windows.Documents.TableCell;
using WpfTableRowGroup = System.Windows.Documents.TableRowGroup;
using WpfTableColumn = System.Windows.Documents.TableColumn;
using WpfFontFamily = System.Windows.Media.FontFamily;
using WpfColor = System.Windows.Media.Color;
using WpfTextAlignment = System.Windows.TextAlignment;
using OpenXmlDrawing = DocumentFormat.OpenXml.Wordprocessing.Drawing;

namespace ApexPrintStudio.Writer.Services;

/// <summary>
/// Full DOCX import and export powered by Microsoft DocumentFormat.OpenXml SDK 3.5.1.
/// Preserves formatted text, headings, lists, tables with cell styles/spans, embedded images,
/// page setup, margins, headers, footers, page numbers, and metadata with graceful fallbacks.
/// </summary>
public sealed class DocxService
{
    private const double TwipsPerMm = 1440.0 / 25.4;
    private const double EmusPerPt = 12700.0;

    public void ExportDocx(WriterDocumentTab tab, string filePath)
    {
        var snapshot = FlowDocumentSnapshotMapper.Capture(tab);
        uint nextDrawingId = 1;

        using var wordDoc = WordprocessingDocument.Create(filePath, WordprocessingDocumentType.Document);
        var mainPart = wordDoc.AddMainDocumentPart();
        mainPart.Document = new Document(new Body());
        var body = mainPart.Document.Body!;

        // Metadata
        wordDoc.PackageProperties.Title = snapshot.Title;
        wordDoc.PackageProperties.Creator = snapshot.Author;
        wordDoc.PackageProperties.Subject = snapshot.Subject;
        wordDoc.PackageProperties.Keywords = snapshot.Keywords;
        wordDoc.PackageProperties.Created = snapshot.CreatedUtc;
        wordDoc.PackageProperties.Modified = DateTime.UtcNow;

        // Styles part for semantic Heading 1-3 definitions
        var stylesPart = mainPart.AddNewPart<StyleDefinitionsPart>();
        stylesPart.Styles = BuildHeadingStyles();
        stylesPart.Styles.Save();

        // Numbering part (1 = bullet, 2 = decimal)
        var numberingPart = mainPart.AddNewPart<NumberingDefinitionsPart>();
        numberingPart.Numbering = BuildNumberingDefinitions();
        numberingPart.Numbering.Save();

        // Header part
        HeaderPart? headerPart = null;
        if (!string.IsNullOrWhiteSpace(tab.Layout.HeaderText))
        {
            headerPart = mainPart.AddNewPart<HeaderPart>();
            headerPart.Header = new Header(
                new Wp.Paragraph(
                    new Wp.ParagraphProperties(new Justification { Val = JustificationValues.Center }),
                    new Wp.Run(
                        new Wp.RunProperties(new Wp.Color { Val = "64748B" }, new Wp.FontSize { Val = "18" }),
                        new Wp.Text(tab.Layout.HeaderText))));
            headerPart.Header.Save();
        }

        // Footer part
        FooterPart? footerPart = null;
        if (!string.IsNullOrWhiteSpace(tab.Layout.FooterText) || tab.Layout.ShowPageNumbers)
        {
            footerPart = mainPart.AddNewPart<FooterPart>();
            var footerPara = new Wp.Paragraph(
                new Wp.ParagraphProperties(new Justification { Val = JustificationValues.Center }));

            if (!string.IsNullOrWhiteSpace(tab.Layout.FooterText))
            {
                footerPara.Append(new Wp.Run(
                    new Wp.RunProperties(new Wp.Color { Val = "64748B" }, new Wp.FontSize { Val = "18" }),
                    new Wp.Text(tab.Layout.FooterText + (tab.Layout.ShowPageNumbers ? "  ·  " : ""))
                    { Space = SpaceProcessingModeValues.Preserve }));
            }

            if (tab.Layout.ShowPageNumbers)
            {
                footerPara.Append(new Wp.Run(
                    new Wp.RunProperties(new Wp.Color { Val = "64748B" }, new Wp.FontSize { Val = "18" }),
                    new Wp.Text("Page ") { Space = SpaceProcessingModeValues.Preserve }));
                footerPara.Append(new SimpleField { Instruction = " PAGE " });
                footerPara.Append(new Wp.Run(
                    new Wp.RunProperties(new Wp.Color { Val = "64748B" }, new Wp.FontSize { Val = "18" }),
                    new Wp.Text(" of ") { Space = SpaceProcessingModeValues.Preserve }));
                footerPara.Append(new SimpleField { Instruction = " NUMPAGES " });
            }

            footerPart.Footer = new Footer(footerPara);
            footerPart.Footer.Save();
        }

        // Export all IR blocks in true order
        var (wMm, hMm) = WriterPaperHelper.GetSizeMm(tab.Layout.PaperSize, tab.Layout.Orientation);
        double contentWidthTwips = Math.Max(1440, (wMm - tab.Layout.MarginLeftMm - tab.Layout.MarginRightMm) * TwipsPerMm);

        foreach (var block in snapshot.Blocks)
        {
            AppendSnapshotBlock(body, mainPart, block, contentWidthTwips, ref nextDrawingId);
        }

        var sectionProps = new SectionProperties(
            new PageSize
            {
                Width = (uint)Math.Round(wMm * TwipsPerMm),
                Height = (uint)Math.Round(hMm * TwipsPerMm),
                Orient = tab.Layout.Orientation == WriterOrientation.Landscape
                    ? PageOrientationValues.Landscape
                    : PageOrientationValues.Portrait
            },
            new PageMargin
            {
                Top = (int)Math.Round(tab.Layout.MarginTopMm * TwipsPerMm),
                Bottom = (int)Math.Round(tab.Layout.MarginBottomMm * TwipsPerMm),
                Left = (uint)Math.Round(tab.Layout.MarginLeftMm * TwipsPerMm),
                Right = (uint)Math.Round(tab.Layout.MarginRightMm * TwipsPerMm),
                Header = (uint)Math.Round(10 * TwipsPerMm),
                Footer = (uint)Math.Round(10 * TwipsPerMm)
            });

        if (headerPart is not null)
            sectionProps.Append(new HeaderReference { Type = HeaderFooterValues.Default, Id = mainPart.GetIdOfPart(headerPart) });
        if (footerPart is not null)
            sectionProps.Append(new FooterReference { Type = HeaderFooterValues.Default, Id = mainPart.GetIdOfPart(footerPart) });

        body.Append(sectionProps);
        mainPart.Document.Save();
    }

    public WriterDocumentTab ImportDocx(string filePath)
    {
        var doc = new FlowDoc
        {
            FontFamily = new WpfFontFamily("Segoe UI"),
            FontSize = 11.0 * (96.0 / 72.0),
            Background = Brushes.White,
            Foreground = Brushes.Black
        };

        var tab = new WriterDocumentTab(doc, Path.GetFileNameWithoutExtension(filePath));

        using var wordDoc = WordprocessingDocument.Open(filePath, isEditable: false);
        var mainPart = wordDoc.MainDocumentPart
            ?? throw new InvalidDataException("Invalid DOCX file: missing main document part.");

        if (!string.IsNullOrWhiteSpace(wordDoc.PackageProperties.Title))
            tab.Metadata.Title = wordDoc.PackageProperties.Title;
        if (!string.IsNullOrWhiteSpace(wordDoc.PackageProperties.Creator))
            tab.Metadata.Author = wordDoc.PackageProperties.Creator;
        if (!string.IsNullOrWhiteSpace(wordDoc.PackageProperties.Subject))
            tab.Metadata.Subject = wordDoc.PackageProperties.Subject;
        if (!string.IsNullOrWhiteSpace(wordDoc.PackageProperties.Keywords))
            tab.Metadata.Keywords = wordDoc.PackageProperties.Keywords;

        var body = mainPart.Document?.Body;
        if (body is null) return tab;

        // Section layout
        var sectPr = body.Elements<SectionProperties>().LastOrDefault();
        if (sectPr is not null)
        {
            var pgSz = sectPr.GetFirstChild<PageSize>();
            if (pgSz?.Width is not null && pgSz?.Height is not null)
            {
                double wMm = pgSz.Width.Value / TwipsPerMm;
                double hMm = pgSz.Height.Value / TwipsPerMm;
                tab.Layout.Orientation = wMm > hMm ? WriterOrientation.Landscape : WriterOrientation.Portrait;
                tab.Layout.PaperSize = MatchPaperSize(Math.Min(wMm, hMm), Math.Max(wMm, hMm));
            }

            var pgMar = sectPr.GetFirstChild<PageMargin>();
            if (pgMar is not null)
            {
                if (pgMar.Top is not null) tab.Layout.MarginTopMm = Math.Round(pgMar.Top.Value / TwipsPerMm, 1);
                if (pgMar.Bottom is not null) tab.Layout.MarginBottomMm = Math.Round(pgMar.Bottom.Value / TwipsPerMm, 1);
                if (pgMar.Left is not null) tab.Layout.MarginLeftMm = Math.Round(pgMar.Left.Value / TwipsPerMm, 1);
                if (pgMar.Right is not null) tab.Layout.MarginRightMm = Math.Round(pgMar.Right.Value / TwipsPerMm, 1);
            }
        }

        // Header & footer
        var firstHeader = mainPart.HeaderParts.FirstOrDefault()?.Header;
        if (firstHeader is not null)
            tab.Layout.HeaderText = string.Join(" ", firstHeader.Descendants<Wp.Text>().Select(t => t.Text)).Trim();

        var firstFooter = mainPart.FooterParts.FirstOrDefault()?.Footer;
        if (firstFooter is not null)
            tab.Layout.FooterText = string.Join(" ", firstFooter.Descendants<Wp.Text>().Select(t => t.Text)).Trim();

        // Walk ALL body child elements in document order (paragraphs, lists, tables, drawings, SDTs, fallbacks).
        ImportOpenXmlElements(body.ChildElements, mainPart, doc.Blocks, tab.Layout);

        if (doc.Blocks.Count == 0)
            doc.Blocks.Add(new WpfParagraph());

        return tab;
    }

    private static void AppendSnapshotBlock(
        OpenXmlCompositeElement container,
        MainDocumentPart mainPart,
        WriterDocBlock block,
        double contentWidthTwips,
        ref uint nextDrawingId)
    {
        switch (block)
        {
            case WriterParagraphBlock p:
                container.Append(CreateOpenXmlParagraph(p));
                break;

            case WriterImageBlock img:
                container.Append(CreateOpenXmlImageParagraph(mainPart, img, ref nextDrawingId));
                break;

            case WriterTableBlock table:
                container.Append(CreateOpenXmlTable(mainPart, table, contentWidthTwips, ref nextDrawingId));
                break;
        }
    }

    private static Wp.Paragraph CreateOpenXmlParagraph(WriterParagraphBlock p)
    {
        var pPr = new Wp.ParagraphProperties();

        if (p.HeadingLevel is >= 1 and <= 6)
            pPr.Append(new ParagraphStyleId { Val = $"Heading{p.HeadingLevel}" });

        pPr.Append(new Justification
        {
            Val = p.Alignment switch
            {
                WpfTextAlignment.Center => JustificationValues.Center,
                WpfTextAlignment.Right => JustificationValues.Right,
                WpfTextAlignment.Justify => JustificationValues.Both,
                _ => JustificationValues.Left
            }
        });

        pPr.Append(new SpacingBetweenLines
        {
            Before = Math.Max(0, (int)Math.Round(p.SpacingBeforePt * 20)).ToString(),
            After = Math.Max(0, (int)Math.Round(p.SpacingAfterPt * 20)).ToString(),
            Line = Math.Max(200, (int)Math.Round(240 * p.LineSpacingMultiplier)).ToString(),
            LineRule = LineSpacingRuleValues.Auto
        });

        if (p.IsListItem)
        {
            pPr.Append(new NumberingProperties(
                new NumberingLevelReference { Val = 0 },
                new NumberingId { Val = p.IsNumberedList ? 2 : 1 }));
        }

        if (p.IsHorizontalRule)
        {
            pPr.Append(new ParagraphBorders(
                new BottomBorder { Val = BorderValues.Single, Color = "CBD5E1", Size = 6, Space = 1 }));
        }

        var wpPara = new Wp.Paragraph(pPr);

        if (p.BreakPageBefore)
            wpPara.Append(new Wp.Run(new Break { Type = BreakValues.Page }));

        foreach (var run in p.Runs)
        {
            if (run.IsLineBreak)
            {
                wpPara.Append(new Wp.Run(new Break()));
                continue;
            }

            var rPr = new Wp.RunProperties();
            if (!string.IsNullOrWhiteSpace(run.FontFamily))
                rPr.Append(new RunFonts { Ascii = run.FontFamily, HighAnsi = run.FontFamily, ComplexScript = run.FontFamily });
            if (run.FontSizePt > 1)
                rPr.Append(new Wp.FontSize { Val = Math.Round(run.FontSizePt * 2).ToString() });
            if (run.Bold) rPr.Append(new Wp.Bold());
            if (run.Italic) rPr.Append(new Wp.Italic());
            if (run.Underline) rPr.Append(new Wp.Underline { Val = UnderlineValues.Single });
            if (run.Strikethrough) rPr.Append(new Strike());
            if (!string.IsNullOrWhiteSpace(run.TextColorHex))
                rPr.Append(new Wp.Color { Val = run.TextColorHex.TrimStart('#') });
            if (!string.IsNullOrWhiteSpace(run.HighlightColorHex))
                rPr.Append(new Highlight { Val = MapToHighlightColor(run.HighlightColorHex) });

            wpPara.Append(new Wp.Run(
                rPr,
                new Wp.Text(run.Text) { Space = SpaceProcessingModeValues.Preserve }));
        }

        return wpPara;
    }

    private static Wp.Paragraph CreateOpenXmlImageParagraph(
        MainDocumentPart mainPart,
        WriterImageBlock img,
        ref uint nextDrawingId)
    {
        var imagePart = mainPart.AddImagePart(ImagePartType.Png);
        using (var ms = new MemoryStream(img.ImageBytes))
            imagePart.FeedData(ms);

        string relId = mainPart.GetIdOfPart(imagePart);
        long cx = Math.Max(12700L, (long)Math.Round(img.DesiredWidthPt * EmusPerPt));
        long cy = Math.Max(12700L, (long)Math.Round(img.DesiredHeightPt * EmusPerPt));
        uint id = nextDrawingId++;
        string name = string.IsNullOrWhiteSpace(img.AltText) ? $"Image {id}" : img.AltText;

        var drawing = new OpenXmlDrawing(
            new DW.Inline(
                new DW.Extent { Cx = cx, Cy = cy },
                new DW.EffectExtent { LeftEdge = 0L, TopEdge = 0L, RightEdge = 0L, BottomEdge = 0L },
                new DW.DocProperties { Id = id, Name = name },
                new DW.NonVisualGraphicFrameDrawingProperties(new A.GraphicFrameLocks { NoChangeAspect = true }),
                new A.Graphic(
                    new A.GraphicData(
                        new PIC.Picture(
                            new PIC.NonVisualPictureProperties(
                                new PIC.NonVisualDrawingProperties { Id = id, Name = $"{name}.png" },
                                new PIC.NonVisualPictureDrawingProperties()),
                            new PIC.BlipFill(
                                new A.Blip { Embed = relId },
                                new A.Stretch(new A.FillRectangle())),
                            new PIC.ShapeProperties(
                                new A.Transform2D(
                                    new A.Offset { X = 0L, Y = 0L },
                                    new A.Extents { Cx = cx, Cy = cy }),
                                new A.PresetGeometry(new A.AdjustValueList()) { Preset = A.ShapeTypeValues.Rectangle })))
                    { Uri = "http://schemas.openxmlformats.org/drawingml/2006/picture" }))
            { DistanceFromTop = 0U, DistanceFromBottom = 0U, DistanceFromLeft = 0U, DistanceFromRight = 0U });

        var pPr = new Wp.ParagraphProperties(
            new Justification
            {
                Val = img.Alignment switch
                {
                    WpfTextAlignment.Left => JustificationValues.Left,
                    WpfTextAlignment.Right => JustificationValues.Right,
                    _ => JustificationValues.Center
                }
            },
            new SpacingBetweenLines { After = Math.Max(0, (int)Math.Round(img.SpacingAfterPt * 20)).ToString() });

        var para = new Wp.Paragraph(pPr);
        if (img.BreakPageBefore)
            para.Append(new Wp.Run(new Break { Type = BreakValues.Page }));
        para.Append(new Wp.Run(drawing));
        return para;
    }

    private static Wp.Table CreateOpenXmlTable(
        MainDocumentPart mainPart,
        WriterTableBlock table,
        double contentWidthTwips,
        ref uint nextDrawingId)
    {
        string borderHex = table.BorderColorHex.TrimStart('#');
        uint borderSz = (uint)Math.Max(2, Math.Round(table.BorderThicknessPt * 8));

        var tblProps = new TableProperties(
            new TableWidth { Width = Math.Round(contentWidthTwips).ToString(), Type = TableWidthUnitValues.Dxa },
            new TableBorders(
                new TopBorder { Val = BorderValues.Single, Color = borderHex, Size = borderSz },
                new BottomBorder { Val = BorderValues.Single, Color = borderHex, Size = borderSz },
                new LeftBorder { Val = BorderValues.Single, Color = borderHex, Size = borderSz },
                new RightBorder { Val = BorderValues.Single, Color = borderHex, Size = borderSz },
                new InsideHorizontalBorder { Val = BorderValues.Single, Color = borderHex, Size = borderSz },
                new InsideVerticalBorder { Val = BorderValues.Single, Color = borderHex, Size = borderSz }));

        var wpTable = new Wp.Table(tblProps);

        // Column grid
        float totalWeight = Math.Max(0.1f, table.ColumnWeights.Sum());
        var grid = new TableGrid();
        foreach (var w in table.ColumnWeights)
        {
            double colTwips = contentWidthTwips * (w / totalWeight);
            grid.Append(new GridColumn { Width = Math.Max(240, Math.Round(colTwips)).ToString() });
        }
        wpTable.Append(grid);

        foreach (var row in table.Rows)
        {
            var wpRow = new Wp.TableRow();
            if (row.IsHeaderRow)
                wpRow.Append(new TableRowProperties(new TableHeader()));

            foreach (var cell in row.Cells)
            {
                var tcPr = new TableCellProperties();
                if (cell.ColumnSpan > 1)
                    tcPr.Append(new GridSpan { Val = cell.ColumnSpan });
                if (!string.IsNullOrWhiteSpace(cell.BackgroundHex))
                    tcPr.Append(new Shading { Val = ShadingPatternValues.Clear, Fill = cell.BackgroundHex.TrimStart('#') });

                tcPr.Append(new TableCellMargin(
                    new TopMargin { Width = Math.Round(cell.PaddingTopPt * 20).ToString(), Type = TableWidthUnitValues.Dxa },
                    new BottomMargin { Width = Math.Round(cell.PaddingBottomPt * 20).ToString(), Type = TableWidthUnitValues.Dxa },
                    new LeftMargin { Width = Math.Round(cell.PaddingLeftPt * 20).ToString(), Type = TableWidthUnitValues.Dxa },
                    new RightMargin { Width = Math.Round(cell.PaddingRightPt * 20).ToString(), Type = TableWidthUnitValues.Dxa }));

                var wpCell = new Wp.TableCell(tcPr);
                foreach (var inner in cell.Blocks)
                    AppendSnapshotBlock(wpCell, mainPart, inner, contentWidthTwips / Math.Max(1, table.ColumnWeights.Count), ref nextDrawingId);

                if (!wpCell.Elements<Wp.Paragraph>().Any())
                    wpCell.Append(new Wp.Paragraph());

                wpRow.Append(wpCell);
            }

            wpTable.Append(wpRow);
        }

        return wpTable;
    }

    private static void ImportOpenXmlElements(
        IEnumerable<OpenXmlElement> elements,
        MainDocumentPart mainPart,
        BlockCollection targetBlocks,
        WriterPageLayout layout)
    {
        WpfList? currentList = null;
        int? currentNumId = null;

        foreach (var element in elements)
        {
            if (element is Wp.Paragraph wpPara)
            {
                var numPr = wpPara.ParagraphProperties?.NumberingProperties;
                int? numId = numPr?.NumberingId?.Val?.Value;

                var embeddedImgs = ExtractEmbeddedImages(wpPara, mainPart, layout);
                var wpfPara = ConvertOpenXmlParagraphToWpf(wpPara);

                if (numId.HasValue)
                {
                    if (currentList is null || currentNumId != numId)
                    {
                        currentList = new WpfList
                        {
                            MarkerStyle = numId.Value == 2 ? TextMarkerStyle.Decimal : TextMarkerStyle.Disc,
                            Margin = new Thickness(18, 0, 0, 6)
                        };
                        targetBlocks.Add(currentList);
                        currentNumId = numId;
                    }
                    currentList.ListItems.Add(new WpfListItem(wpfPara));
                }
                else
                {
                    currentList = null;
                    currentNumId = null;
                    if (wpfPara.Inlines.Count > 0 || embeddedImgs.Count == 0)
                        targetBlocks.Add(wpfPara);
                }

                foreach (var imgBlock in embeddedImgs)
                {
                    currentList = null;
                    currentNumId = null;
                    targetBlocks.Add(imgBlock);
                }
            }
            else if (element is Wp.Table wpTable)
            {
                currentList = null;
                currentNumId = null;
                targetBlocks.Add(ConvertOpenXmlTableToWpf(wpTable, mainPart, layout));
            }
            else if (element is SdtBlock sdt && sdt.SdtContentBlock is not null)
            {
                // Structured Document Tags (content controls): import inner content gracefully.
                ImportOpenXmlElements(sdt.SdtContentBlock.ChildElements, mainPart, targetBlocks, layout);
            }
            else if (element is not SectionProperties)
            {
                // Preserve readable text from unsupported Word constructs instead of silently dropping content.
                var fallbackText = element.InnerText?.Trim();
                if (!string.IsNullOrEmpty(fallbackText))
                {
                    currentList = null;
                    currentNumId = null;
                    targetBlocks.Add(new WpfParagraph(new WpfRun(fallbackText)) { Margin = new Thickness(0, 0, 0, 6) });
                }
            }
        }
    }

    private static WpfTable ConvertOpenXmlTableToWpf(Wp.Table wpTable, MainDocumentPart mainPart, WriterPageLayout layout)
    {
        var wpfTable = new WpfTable
        {
            CellSpacing = 0,
            BorderBrush = new SolidColorBrush(WpfColor.FromRgb(203, 213, 225)),
            BorderThickness = new Thickness(0.75),
            Margin = new Thickness(0, 4, 0, 10)
        };

        var gridCols = wpTable.GetFirstChild<TableGrid>()?.Elements<GridColumn>().ToList() ?? [];
        foreach (var gc in gridCols)
        {
            double widthVal = double.TryParse(gc.Width?.Value, out double tw) ? Math.Max(0.2, tw / 1440.0) : 1.0;
            wpfTable.Columns.Add(new WpfTableColumn { Width = new GridLength(widthVal, GridUnitType.Star) });
        }

        var group = new WpfTableRowGroup();
        foreach (var wpRow in wpTable.Elements<Wp.TableRow>())
        {
            var wpfRow = new WpfTableRow();
            if (wpRow.TableRowProperties?.GetFirstChild<TableHeader>() is not null)
                wpfRow.Tag = "Header";

            foreach (var wpCell in wpRow.Elements<Wp.TableCell>())
            {
                var wpfCell = new WpfTableCell
                {
                    BorderBrush = new SolidColorBrush(WpfColor.FromRgb(203, 213, 225)),
                    BorderThickness = new Thickness(0.5),
                    Padding = new Thickness(6, 4, 6, 4)
                };

                var tcPr = wpCell.TableCellProperties;
                if (tcPr?.GridSpan?.Val?.Value is int span && span > 1)
                    wpfCell.ColumnSpan = span;

                if (tcPr?.Shading?.Fill?.Value is string fill && fill.Length == 6 && !string.Equals(fill, "auto", StringComparison.OrdinalIgnoreCase))
                {
                    try
                    {
                        var col = (WpfColor)ColorConverter.ConvertFromString("#" + fill);
                        wpfCell.Background = new SolidColorBrush(col);
                    }
                    catch { }
                }

                ImportOpenXmlElements(wpCell.ChildElements.Where(c => c is not TableCellProperties), mainPart, wpfCell.Blocks, layout);
                if (wpfCell.Blocks.Count == 0)
                    wpfCell.Blocks.Add(new WpfParagraph { Margin = new Thickness(0) });

                wpfRow.Cells.Add(wpfCell);
            }

            group.Rows.Add(wpfRow);
        }

        wpfTable.RowGroups.Add(group);
        return wpfTable;
    }

    private static List<BlockUIContainer> ExtractEmbeddedImages(Wp.Paragraph wpPara, MainDocumentPart mainPart, WriterPageLayout layout)
    {
        var containers = new List<BlockUIContainer>();
        double maxDipW = Math.Max(120, (layout.PageWidthMm - layout.MarginLeftMm - layout.MarginRightMm) * (96.0 / 25.4));

        foreach (var blip in wpPara.Descendants<A.Blip>())
        {
            var embedId = blip.Embed?.Value;
            if (string.IsNullOrWhiteSpace(embedId)) continue;

            try
            {
                if (mainPart.GetPartById(embedId) is not ImagePart imgPart) continue;
                using var stream = imgPart.GetStream();
                using var ms = new MemoryStream();
                stream.CopyTo(ms);
                ms.Position = 0;

                var bmp = new BitmapImage();
                bmp.BeginInit();
                bmp.StreamSource = ms;
                bmp.CacheOption = BitmapCacheOption.OnLoad;
                bmp.EndInit();
                bmp.Freeze();

                var img = new WpfImage
                {
                    Source = bmp,
                    MaxWidth = maxDipW,
                    Stretch = Stretch.Uniform
                };

                containers.Add(new BlockUIContainer(img) { Margin = new Thickness(0, 6, 0, 10) });
            }
            catch
            {
                // Skip corrupted or unsupported embedded drawings cleanly without aborting import.
            }
        }

        return containers;
    }

    private static WpfParagraph ConvertOpenXmlParagraphToWpf(Wp.Paragraph wpPara)
    {
        var wpfPara = new WpfParagraph { Margin = new Thickness(0, 0, 0, 8) };
        var pPr = wpPara.ParagraphProperties;

        var styleId = pPr?.ParagraphStyleId?.Val?.Value;
        if (styleId is not null && styleId.StartsWith("Heading", StringComparison.OrdinalIgnoreCase) &&
            int.TryParse(styleId.AsSpan(7), out int hLevel) && hLevel is >= 1 and <= 6)
        {
            wpfPara.Tag = $"H{hLevel}";
            wpfPara.FontWeight = FontWeights.SemiBold;
            wpfPara.FontSize = (hLevel switch { 1 => 22, 2 => 17, 3 => 14, _ => 12 }) * (96.0 / 72.0);
        }

        if (pPr?.ParagraphBorders?.BottomBorder is not null && string.IsNullOrWhiteSpace(wpPara.InnerText))
        {
            wpfPara.Tag = "HR";
            wpfPara.BorderBrush = new SolidColorBrush(WpfColor.FromRgb(203, 213, 225));
            wpfPara.BorderThickness = new Thickness(0, 0, 0, 1);
            wpfPara.FontSize = 4;
            return wpfPara;
        }

        var jc = pPr?.Justification?.Val?.Value;
        if (jc == JustificationValues.Center) wpfPara.TextAlignment = WpfTextAlignment.Center;
        else if (jc == JustificationValues.Right) wpfPara.TextAlignment = WpfTextAlignment.Right;
        else if (jc == JustificationValues.Both) wpfPara.TextAlignment = WpfTextAlignment.Justify;

        var afterRaw = pPr?.SpacingBetweenLines?.After?.Value;
        if (int.TryParse(afterRaw, out int afterTwips))
            wpfPara.Margin = new Thickness(0, 0, 0, afterTwips / 20.0 * (96.0 / 72.0));

        foreach (var child in wpPara.Elements())
        {
            if (child is Wp.Run wpRun)
            {
                if (wpRun.Elements<Break>().Any(b => b.Type?.Value == BreakValues.Page))
                    wpfPara.BreakPageBefore = true;

                var rPr = wpRun.RunProperties;
                var textContent = string.Concat(wpRun.Elements<Wp.Text>().Select(t => t.Text));
                if (!string.IsNullOrEmpty(textContent))
                {
                    var run = new WpfRun(textContent);

                    if (rPr?.RunFonts?.Ascii?.Value is string ff && !string.IsNullOrWhiteSpace(ff))
                        run.FontFamily = new WpfFontFamily(ff);
                    if (rPr?.FontSize?.Val?.Value is string fs && double.TryParse(fs, out double halfPts))
                        run.FontSize = (halfPts / 2.0) * (96.0 / 72.0);
                    if (rPr?.Bold is not null) run.FontWeight = FontWeights.Bold;
                    if (rPr?.Italic is not null) run.FontStyle = FontStyles.Italic;

                    var decorations = new TextDecorationCollection();
                    if (rPr?.Underline is not null) decorations.Add(TextDecorations.Underline);
                    if (rPr?.Strike is not null) decorations.Add(TextDecorations.Strikethrough);
                    if (decorations.Count > 0) run.TextDecorations = decorations;

                    if (rPr?.Color?.Val?.Value is string hex && hex.Length == 6)
                    {
                        try
                        {
                            var col = (WpfColor)ColorConverter.ConvertFromString("#" + hex);
                            run.Foreground = new SolidColorBrush(col);
                        }
                        catch { }
                    }

                    if (rPr?.Highlight?.Val?.Value is HighlightColorValues hl)
                    {
                        var hlColor = MapFromHighlightColor(hl);
                        if (hlColor.HasValue) run.Background = new SolidColorBrush(hlColor.Value);
                    }

                    wpfPara.Inlines.Add(run);
                }

                if (wpRun.Elements<Break>().Any(b => b.Type?.Value != BreakValues.Page))
                    wpfPara.Inlines.Add(new LineBreak());
            }
        }

        return wpfPara;
    }

    private static Styles BuildHeadingStyles()
    {
        return new Styles(
            CreateHeadingStyle("Heading1", "heading 1", "44", "1E293B", "240"),
            CreateHeadingStyle("Heading2", "heading 2", "34", "1E293B", "180"),
            CreateHeadingStyle("Heading3", "heading 3", "28", "334155", "120"));
    }

    private static Wp.Style CreateHeadingStyle(string id, string name, string halfPts, string hex, string beforeTwips)
    {
        return new Wp.Style(
            new StyleName { Val = name },
            new StyleParagraphProperties(
                new SpacingBetweenLines { Before = beforeTwips, After = "80" },
                new KeepNext()),
            new StyleRunProperties(
                new Wp.Bold(),
                new Wp.Color { Val = hex },
                new Wp.FontSize { Val = halfPts }))
        {
            Type = StyleValues.Paragraph,
            StyleId = id
        };
    }

    private static Numbering BuildNumberingDefinitions()
    {
        return new Numbering(
            new AbstractNum(
                new Level(
                    new NumberingFormat { Val = NumberFormatValues.Bullet },
                    new LevelText { Val = "•" },
                    new PreviousParagraphProperties(new Indentation { Left = "540", Hanging = "260" }))
                { LevelIndex = 0 })
            { AbstractNumberId = 1 },
            new AbstractNum(
                new Level(
                    new NumberingFormat { Val = NumberFormatValues.Decimal },
                    new LevelText { Val = "%1." },
                    new PreviousParagraphProperties(new Indentation { Left = "540", Hanging = "260" }))
                { LevelIndex = 0 })
            { AbstractNumberId = 2 },
            new NumberingInstance(new AbstractNumId { Val = 1 }) { NumberID = 1 },
            new NumberingInstance(new AbstractNumId { Val = 2 }) { NumberID = 2 });
    }

    private static WriterPaperSize MatchPaperSize(double shortMm, double longMm)
    {
        if (Math.Abs(shortMm - 297) < 4 && Math.Abs(longMm - 420) < 4) return WriterPaperSize.A3;
        if (Math.Abs(shortMm - 148) < 4 && Math.Abs(longMm - 210) < 4) return WriterPaperSize.A5;
        if (Math.Abs(shortMm - 215.9) < 4 && Math.Abs(longMm - 279.4) < 4) return WriterPaperSize.Letter;
        if (Math.Abs(shortMm - 215.9) < 4 && Math.Abs(longMm - 355.6) < 4) return WriterPaperSize.Legal;
        return WriterPaperSize.A4;
    }

    private static HighlightColorValues MapToHighlightColor(string hex)
    {
        try
        {
            var c = (WpfColor)ColorConverter.ConvertFromString(hex);
            if (c.R > 200 && c.G > 200 && c.B < 160) return HighlightColorValues.Yellow;
            if (c.G > 180 && c.R < 200 && c.B < 220) return HighlightColorValues.Green;
            if (c.B > 200 && c.G > 200 && c.R < 190) return HighlightColorValues.Cyan;
            if (c.R > 210 && c.B > 200) return HighlightColorValues.Magenta;
            if (c.R > 200 && c.G < 140 && c.B < 140) return HighlightColorValues.Red;
        }
        catch { }
        return HighlightColorValues.LightGray;
    }

    private static WpfColor? MapFromHighlightColor(HighlightColorValues val)
    {
        if (val == HighlightColorValues.Yellow) return Colors.Yellow;
        if (val == HighlightColorValues.Green) return Colors.LightGreen;
        if (val == HighlightColorValues.Cyan) return Colors.Cyan;
        if (val == HighlightColorValues.Magenta) return Colors.Violet;
        if (val == HighlightColorValues.Red) return Colors.LightCoral;
        if (val == HighlightColorValues.LightGray) return Colors.LightGray;
        return null;
    }
}

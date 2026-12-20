using System.Windows;
using ApexPrintStudio.Helpers;
using ApexPrintStudio.Models;

namespace ApexPrintStudio.Printing;

public static class PrintLayoutEngine
{
    public static (int Columns, int Rows) ResolveGrid(PrintSettings settings) => settings.LayoutMode switch
    {
        LayoutMode.OnePerPage => (1, 1),
        LayoutMode.TwoPerPage => (1, 2),
        LayoutMode.FourPerPage => (2, 2),
        LayoutMode.SixPerPage => (2, 3),
        LayoutMode.NinePerPage => (3, 3),
        LayoutMode.CustomGrid => (Math.Clamp(settings.CustomColumns, 1, 10), Math.Clamp(settings.CustomRows, 1, 10)),
        _ => (1, 1)
    };

    public static (double WidthMm, double HeightMm) ResolvePaperMm(
        PrintSettings settings,
        IReadOnlyList<PaperSizeOption>? availableSizes = null)
    {
        if (string.Equals(settings.PaperSizeId, "Custom", StringComparison.OrdinalIgnoreCase))
        {
            return (Math.Max(25, settings.CustomPaperWidthMm), Math.Max(25, settings.CustomPaperHeightMm));
        }

        var match = (availableSizes ?? PaperSizeOption.StandardSizes)
            .FirstOrDefault(s => string.Equals(s.Id, settings.PaperSizeId, StringComparison.OrdinalIgnoreCase))
            ?? PaperSizeOption.StandardSizes[0];

        return (match.WidthMm, match.HeightMm);
    }

    public static IReadOnlyList<PageLayoutModel> BuildPages(
        IReadOnlyList<ImageItem> images,
        PrintSettings settings,
        IReadOnlyList<PaperSizeOption>? availableSizes = null)
    {
        if (images.Count == 0)
            return [];

        var (baseW, baseH) = ResolvePaperMm(settings, availableSizes);
        var (cols, rows) = ResolveGrid(settings);
        int perPage = Math.Max(1, cols * rows);
        int totalPages = (int)Math.Ceiling((double)images.Count / perPage);

        var pages = new List<PageLayoutModel>(totalPages);
        double footerMm = settings.ShowPageNumbers ? 8.0 : 0.0;
        double labelMm = (settings.ShowCaption || settings.ShowFileName || settings.ShowFileDate) ? 6.5 : 0.0;

        for (int pageIdx = 0; pageIdx < totalPages; pageIdx++)
        {
            int start = pageIdx * perPage;
            var pageImages = images.Skip(start).Take(perPage).ToList();

            bool isLandscape = settings.Orientation switch
            {
                PrintOrientationMode.Landscape => true,
                PrintOrientationMode.Portrait => false,
                PrintOrientationMode.AutoDetect => ResolveAutoOrientation(pageImages, cols, rows),
                _ => false
            };

            double pageWmm = isLandscape ? Math.Max(baseW, baseH) : Math.Min(baseW, baseH);
            double pageHmm = isLandscape ? Math.Min(baseW, baseH) : Math.Max(baseW, baseH);

            double pageWDip = UnitConverter.MmToDip(pageWmm);
            double pageHDip = UnitConverter.MmToDip(pageHmm);

            double marginTopDip = UnitConverter.MmToDip(settings.MarginTopMm);
            double marginBottomDip = UnitConverter.MmToDip(settings.MarginBottomMm);
            double marginLeftDip = UnitConverter.MmToDip(settings.MarginLeftMm);
            double marginRightDip = UnitConverter.MmToDip(settings.MarginRightMm);
            double footerDip = UnitConverter.MmToDip(footerMm);
            double spacingDip = UnitConverter.MmToDip(settings.ImageSpacingMm);
            double labelDip = UnitConverter.MmToDip(labelMm);

            double contentW = Math.Max(20, pageWDip - marginLeftDip - marginRightDip);
            double contentH = Math.Max(20, pageHDip - marginTopDip - marginBottomDip - footerDip);

            var contentRect = new Rect(marginLeftDip, marginTopDip, contentW, contentH);
            var footerRect = new Rect(
                marginLeftDip,
                pageHDip - marginBottomDip - footerDip,
                contentW,
                footerDip);

            // Flip rows/cols nicely for 2-up/6-up on landscape sheets to keep cells balanced.
            int effCols = cols;
            int effRows = rows;
            if (isLandscape && rows > cols)
            {
                effCols = rows;
                effRows = cols;
            }

            double cellW = Math.Max(10, (contentW - spacingDip * (effCols - 1)) / effCols);
            double cellH = Math.Max(10, (contentH - spacingDip * (effRows - 1)) / effRows);

            var placements = new List<ImagePlacementModel>(pageImages.Count);
            for (int i = 0; i < pageImages.Count; i++)
            {
                var item = pageImages[i];
                int r = i / effCols;
                int c = i % effCols;

                double cellX = contentRect.Left + c * (cellW + spacingDip);
                double cellY = contentRect.Top + r * (cellH + spacingDip);
                var cellRect = new Rect(cellX, cellY, cellW, cellH);

                double availableH = Math.Max(8, cellH - labelDip);
                var imageArea = new Rect(cellX, cellY, cellW, availableH);

                int extraAutoRotate = 0;
                if (settings.AutoRotateToFit && settings.Orientation != PrintOrientationMode.AutoDetect && perPage > 1)
                {
                    bool cellLandscape = imageArea.Width > imageArea.Height * 1.05;
                    bool cellPortrait = imageArea.Height > imageArea.Width * 1.05;
                    if ((cellLandscape && !item.IsLandscape) || (cellPortrait && item.IsLandscape))
                    {
                        extraAutoRotate = 90;
                    }
                }

                int totalRotation = ((item.RotationDegrees + extraAutoRotate) % 360 + 360) % 360;
                double imgW = item.PixelWidth > 0 ? (totalRotation % 180 == 0 ? item.PixelWidth : item.PixelHeight) : 1000;
                double imgH = item.PixelHeight > 0 ? (totalRotation % 180 == 0 ? item.PixelHeight : item.PixelWidth) : 1000;

                var drawRect = CalculateDrawRect(item, imgW, imgH, imageArea, settings);
                bool shouldClip = settings.ScaleMode is ImageScaleMode.FillPage or ImageScaleMode.OriginalSize;

                string? labelText = BuildLabelText(item, settings);
                var labelRect = labelText is not null
                    ? new Rect(cellX, cellY + availableH + 1.5, cellW, Math.Max(10, labelDip - 1.5))
                    : Rect.Empty;

                placements.Add(new ImagePlacementModel
                {
                    Image = item,
                    CellRectDip = cellRect,
                    DrawRectDip = drawRect,
                    ClipRectDip = imageArea,
                    TotalRotationDegrees = totalRotation,
                    ShouldClip = shouldClip,
                    LabelText = labelText,
                    LabelRectDip = labelRect
                });
            }

            pages.Add(new PageLayoutModel
            {
                PageIndex = pageIdx,
                TotalPages = totalPages,
                PageWidthDip = pageWDip,
                PageHeightDip = pageHDip,
                PageWidthMm = pageWmm,
                PageHeightMm = pageHmm,
                IsLandscape = isLandscape,
                ContentRectDip = contentRect,
                FooterRectDip = footerRect,
                Placements = placements,
                PageNumberText = settings.ShowPageNumbers ? $"Page {pageIdx + 1} of {totalPages}" : null
            });
        }

        return pages;
    }

    private static bool ResolveAutoOrientation(IReadOnlyList<ImageItem> pageImages, int cols, int rows)
    {
        if (pageImages.Count == 1)
            return pageImages[0].IsLandscape;

        int landscapeCount = pageImages.Count(i => i.IsLandscape);
        bool mostlyLandscape = landscapeCount > pageImages.Count / 2.0;
        return cols > rows ? !mostlyLandscape : mostlyLandscape;
    }

    private static Rect CalculateDrawRect(
        ImageItem item,
        double imgW,
        double imgH,
        Rect area,
        PrintSettings settings)
    {
        double targetW;
        double targetH;

        switch (settings.ScaleMode)
        {
            case ImageScaleMode.FitToPage:
                if (settings.PreserveAspectRatio)
                {
                    double scale = Math.Min(area.Width / imgW, area.Height / imgH);
                    targetW = imgW * scale;
                    targetH = imgH * scale;
                }
                else
                {
                    targetW = area.Width;
                    targetH = area.Height;
                }
                break;

            case ImageScaleMode.FillPage:
                if (settings.PreserveAspectRatio)
                {
                    double scale = Math.Max(area.Width / imgW, area.Height / imgH);
                    targetW = imgW * scale;
                    targetH = imgH * scale;
                }
                else
                {
                    targetW = area.Width;
                    targetH = area.Height;
                }
                break;

            case ImageScaleMode.OriginalSize:
                targetW = UnitConverter.PixelsToDip((int)Math.Round(imgW), item.DpiX);
                targetH = UnitConverter.PixelsToDip((int)Math.Round(imgH), item.DpiY);
                break;

            case ImageScaleMode.CustomSize:
                double desiredW = UnitConverter.MmToDip(settings.CustomImageWidthMm);
                double desiredH = UnitConverter.MmToDip(settings.CustomImageHeightMm);
                if (settings.PreserveAspectRatio)
                {
                    double scale = Math.Min(desiredW / imgW, desiredH / imgH);
                    targetW = imgW * scale;
                    targetH = imgH * scale;
                }
                else
                {
                    targetW = desiredW;
                    targetH = desiredH;
                }
                break;

            default:
                targetW = area.Width;
                targetH = area.Height;
                break;
        }

        double x = settings.CenterImage ? area.Left + (area.Width - targetW) / 2.0 : area.Left;
        double y = settings.CenterImage ? area.Top + (area.Height - targetH) / 2.0 : area.Top;

        return new Rect(x, y, Math.Max(1, targetW), Math.Max(1, targetH));
    }

    private static string? BuildLabelText(ImageItem item, PrintSettings settings)
    {
        var parts = new List<string>();
        if (settings.ShowCaption && !string.IsNullOrWhiteSpace(item.Caption))
            parts.Add(item.Caption.Trim());
        if (settings.ShowFileName)
            parts.Add(item.FileName);
        if (settings.ShowFileDate)
            parts.Add(item.FileDate.ToString("yyyy-MM-dd"));

        return parts.Count > 0 ? string.Join(" · ", parts) : null;
    }
}

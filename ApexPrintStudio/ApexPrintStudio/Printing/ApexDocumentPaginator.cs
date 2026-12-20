using System.Globalization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using ApexPrintStudio.Helpers;
using ApexPrintStudio.ImageProcessing;
using ApexPrintStudio.Models;

namespace ApexPrintStudio.Printing;

/// <summary>
/// Renders exact physical pages into WPF DrawingVisuals for XPS spool submission.
/// </summary>
public sealed class ApexDocumentPaginator : DocumentPaginator
{
    private readonly IReadOnlyList<PageLayoutModel> _pages;
    private readonly PrintSettings _settings;
    private readonly ImageLoaderService _imageLoader;
    private readonly Action<int, int>? _onPageRendered;
    private Size _pageSize;

    public ApexDocumentPaginator(
        IReadOnlyList<PageLayoutModel> pages,
        PrintSettings settings,
        ImageLoaderService imageLoader,
        Action<int, int>? onPageRendered = null)
    {
        _pages = pages;
        _settings = settings;
        _imageLoader = imageLoader;
        _onPageRendered = onPageRendered;
        _pageSize = pages.Count > 0
            ? new Size(pages[0].PageWidthDip, pages[0].PageHeightDip)
            : new Size(UnitConverter.MmToDip(210), UnitConverter.MmToDip(297));
    }

    public override bool IsPageCountValid => true;
    public override int PageCount => _pages.Count;
    public override IDocumentPaginatorSource? Source => null;

    public override Size PageSize
    {
        get => _pageSize;
        set => _pageSize = value;
    }

    public override DocumentPage GetPage(int pageNumber)
    {
        if (pageNumber < 0 || pageNumber >= _pages.Count)
            return DocumentPage.Missing;

        var layout = _pages[pageNumber];
        var visual = new DrawingVisual();
        var size = new Size(layout.PageWidthDip, layout.PageHeightDip);

        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, size.Width, size.Height));

            bool grayscale = _settings.ColorMode == PrintColorMode.Grayscale;
            Pen? borderPen = null;
            if (_settings.ShowBorder)
            {
                var brush = ParseBrush(_settings.BorderColorHex, Colors.LightGray);
                brush.Freeze();
                borderPen = new Pen(brush, UnitConverter.PointsToDip(_settings.BorderThicknessPt));
                borderPen.Freeze();
            }

            var textBrush = new SolidColorBrush(Color.FromRgb(45, 55, 72));
            textBrush.Freeze();
            var typeface = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);

            int maxDecodePx = _settings.Quality switch
            {
                PrintQualityOption.Draft => 1400,
                PrintQualityOption.Normal => 2200,
                PrintQualityOption.High => 3200,
                PrintQualityOption.Photo => 4800,
                _ => 2600
            };

            foreach (var placement in layout.Placements)
            {
                try
                {
                    using var skBitmap = _imageLoader.DecodeOrientedBitmap(placement.Image.FilePath, maxDecodePx);
                    var wpfBitmap = ImageRenderHelper.RenderProcessedBitmap(
                        skBitmap,
                        placement.TotalRotationDegrees,
                        grayscale,
                        maxDecodePx);

                    if (placement.ShouldClip)
                    {
                        dc.PushClip(new RectangleGeometry(placement.ClipRectDip));
                    }

                    dc.DrawImage(wpfBitmap, placement.DrawRectDip);

                    if (placement.ShouldClip)
                    {
                        dc.Pop();
                    }

                    if (borderPen is not null)
                    {
                        var frameRect = placement.ShouldClip ? placement.ClipRectDip : placement.DrawRectDip;
                        dc.DrawRectangle(null, borderPen, frameRect);
                    }
                }
                catch
                {
                    // Draw a clear diagnostic box on the page only if decoding fails at spool time.
                    var errPen = new Pen(Brushes.Crimson, 1.0);
                    errPen.Freeze();
                    dc.DrawRectangle(Brushes.WhiteSmoke, errPen, placement.ClipRectDip);
                }

                if (!string.IsNullOrWhiteSpace(placement.LabelText))
                {
                    var label = new FormattedText(
                        placement.LabelText,
                        CultureInfo.CurrentCulture,
                        FlowDirection.LeftToRight,
                        typeface,
                        UnitConverter.PointsToDip(8.5),
                        textBrush,
                        1.0)
                    {
                        MaxTextWidth = placement.LabelRectDip.Width,
                        TextAlignment = TextAlignment.Center,
                        Trimming = TextTrimming.CharacterEllipsis,
                        MaxLineCount = 1
                    };
                    dc.DrawText(label, new Point(placement.LabelRectDip.Left, placement.LabelRectDip.Top + 1));
                }
            }

            if (!string.IsNullOrWhiteSpace(layout.PageNumberText))
            {
                var footer = new FormattedText(
                    layout.PageNumberText,
                    CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight,
                    typeface,
                    UnitConverter.PointsToDip(8.5),
                    textBrush,
                    1.0)
                {
                    MaxTextWidth = layout.FooterRectDip.Width,
                    TextAlignment = TextAlignment.Center
                };
                dc.DrawText(footer, new Point(layout.FooterRectDip.Left, layout.FooterRectDip.Top + 4));
            }
        }

        _onPageRendered?.Invoke(pageNumber + 1, _pages.Count);
        return new DocumentPage(visual, size, new Rect(size), new Rect(size));
    }

    private static SolidColorBrush ParseBrush(string hex, Color fallback)
    {
        try
        {
            var converted = ColorConverter.ConvertFromString(hex);
            if (converted is Color c) return new SolidColorBrush(c);
        }
        catch
        {
        }
        return new SolidColorBrush(fallback);
    }
}

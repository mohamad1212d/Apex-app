using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using ApexPrintStudio.Helpers;
using ApexPrintStudio.Models;

namespace ApexPrintStudio.Views;

/// <summary>
/// Renders the exact calculated PageLayoutModel proportionally onto a paper sheet.
/// Matches the geometry output by ApexDocumentPaginator 1:1.
/// </summary>
public partial class PrintPreviewControl : UserControl
{
    public static readonly DependencyProperty PageLayoutProperty =
        DependencyProperty.Register(
            nameof(PageLayout),
            typeof(PageLayoutModel),
            typeof(PrintPreviewControl),
            new PropertyMetadata(null, OnLayoutPropertyChanged));

    public static readonly DependencyProperty SettingsProperty =
        DependencyProperty.Register(
            nameof(Settings),
            typeof(PrintSettings),
            typeof(PrintPreviewControl),
            new PropertyMetadata(null, OnLayoutPropertyChanged));

    public PrintPreviewControl()
    {
        InitializeComponent();
    }

    public PageLayoutModel? PageLayout
    {
        get => (PageLayoutModel?)GetValue(PageLayoutProperty);
        set => SetValue(PageLayoutProperty, value);
    }

    public PrintSettings? Settings
    {
        get => (PrintSettings?)GetValue(SettingsProperty);
        set => SetValue(SettingsProperty, value);
    }

    private static void OnLayoutPropertyChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is PrintPreviewControl control)
            control.RenderPreview();
    }

    private void OnHostSizeChanged(object sender, SizeChangedEventArgs e) => RenderPreview();

    private void RenderPreview()
    {
        PreviewCanvas.Children.Clear();
        var layout = PageLayout;
        var settings = Settings;
        if (layout is null || settings is null)
            return;

        double hostW = RootHost.ActualWidth;
        double hostH = RootHost.ActualHeight;
        if (hostW < 40 || hostH < 40) return;

        const double padding = 28.0;
        double scale = Math.Min(
            (hostW - padding * 2) / layout.PageWidthDip,
            (hostH - padding * 2) / layout.PageHeightDip);
        scale = Math.Max(0.05, scale);

        double sheetW = layout.PageWidthDip * scale;
        double sheetH = layout.PageHeightDip * scale;
        double sheetLeft = (hostW - sheetW) / 2.0;
        double sheetTop = (hostH - sheetH) / 2.0;

        var paperBorder = new Border
        {
            Width = sheetW,
            Height = sheetH,
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(210, 214, 220)),
            BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect
            {
                BlurRadius = 22,
                ShadowDepth = 6,
                Direction = 270,
                Opacity = 0.35,
                Color = Colors.Black
            }
        };

        var sheetCanvas = new Canvas
        {
            Width = sheetW,
            Height = sheetH,
            ClipToBounds = true
        };
        paperBorder.Child = sheetCanvas;

        // Subtle margin guide rectangle
        var marginGuide = new Rectangle
        {
            Width = layout.ContentRectDip.Width * scale,
            Height = layout.ContentRectDip.Height * scale,
            Stroke = new SolidColorBrush(Color.FromArgb(90, 59, 130, 246)),
            StrokeThickness = 1,
            StrokeDashArray = new DoubleCollection { 4, 4 },
            IsHitTestVisible = false
        };
        Canvas.SetLeft(marginGuide, layout.ContentRectDip.Left * scale);
        Canvas.SetTop(marginGuide, layout.ContentRectDip.Top * scale);
        sheetCanvas.Children.Add(marginGuide);

        Brush borderBrush = ParseBrush(settings.BorderColorHex, Colors.LightGray);
        double borderThicknessPx = Math.Max(1.0, UnitConverter.PointsToDip(settings.BorderThicknessPt) * scale);
        bool grayscale = settings.ColorMode == PrintColorMode.Grayscale;

        foreach (var placement in layout.Placements)
        {
            var clipRect = new Rect(
                placement.ClipRectDip.Left * scale,
                placement.ClipRectDip.Top * scale,
                placement.ClipRectDip.Width * scale,
                placement.ClipRectDip.Height * scale);

            var drawRect = new Rect(
                placement.DrawRectDip.Left * scale,
                placement.DrawRectDip.Top * scale,
                placement.DrawRectDip.Width * scale,
                placement.DrawRectDip.Height * scale);

            var container = new Canvas
            {
                Width = clipRect.Width,
                Height = clipRect.Height,
                ClipToBounds = placement.ShouldClip
            };
            Canvas.SetLeft(container, clipRect.Left);
            Canvas.SetTop(container, clipRect.Top);

            if (placement.Image.Thumbnail is not null)
            {
                var img = new Image
                {
                    Source = placement.Image.Thumbnail,
                    Stretch = Stretch.Fill,
                    Width = drawRect.Width,
                    Height = drawRect.Height,
                    RenderTransformOrigin = new Point(0.5, 0.5),
                    RenderTransform = new RotateTransform(placement.TotalRotationDegrees)
                };

                if (grayscale)
                {
                    var source = new System.Windows.Media.Imaging.FormatConvertedBitmap(
                        placement.Image.Thumbnail,
                        PixelFormats.Gray8,
                        null,
                        0);
                    source.Freeze();
                    img.Source = source;
                }

                if (placement.TotalRotationDegrees % 180 != 0)
                {
                    img.Width = drawRect.Height;
                    img.Height = drawRect.Width;
                    Canvas.SetLeft(img, (drawRect.Left - clipRect.Left) + (drawRect.Width - drawRect.Height) / 2.0);
                    Canvas.SetTop(img, (drawRect.Top - clipRect.Top) + (drawRect.Height - drawRect.Width) / 2.0);
                }
                else
                {
                    Canvas.SetLeft(img, drawRect.Left - clipRect.Left);
                    Canvas.SetTop(img, drawRect.Top - clipRect.Top);
                }

                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                container.Children.Add(img);
            }

            if (settings.ShowBorder)
            {
                var frame = new Rectangle
                {
                    Stroke = borderBrush,
                    StrokeThickness = borderThicknessPx,
                    IsHitTestVisible = false
                };

                if (placement.ShouldClip)
                {
                    frame.Width = clipRect.Width;
                    frame.Height = clipRect.Height;
                    Canvas.SetLeft(frame, 0);
                    Canvas.SetTop(frame, 0);
                }
                else
                {
                    frame.Width = drawRect.Width;
                    frame.Height = drawRect.Height;
                    Canvas.SetLeft(frame, drawRect.Left - clipRect.Left);
                    Canvas.SetTop(frame, drawRect.Top - clipRect.Top);
                }

                container.Children.Add(frame);
            }

            sheetCanvas.Children.Add(container);

            if (!string.IsNullOrWhiteSpace(placement.LabelText))
            {
                var label = new TextBlock
                {
                    Text = placement.LabelText,
                    FontSize = Math.Max(7, UnitConverter.PointsToDip(8.5) * scale),
                    Foreground = new SolidColorBrush(Color.FromRgb(45, 55, 72)),
                    Width = placement.LabelRectDip.Width * scale,
                    TextAlignment = TextAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis
                };
                Canvas.SetLeft(label, placement.LabelRectDip.Left * scale);
                Canvas.SetTop(label, placement.LabelRectDip.Top * scale);
                sheetCanvas.Children.Add(label);
            }
        }

        if (!string.IsNullOrWhiteSpace(layout.PageNumberText))
        {
            var footer = new TextBlock
            {
                Text = layout.PageNumberText,
                FontSize = Math.Max(8, UnitConverter.PointsToDip(8.5) * scale),
                Foreground = new SolidColorBrush(Color.FromRgb(71, 85, 105)),
                Width = layout.FooterRectDip.Width * scale,
                TextAlignment = TextAlignment.Center
            };
            Canvas.SetLeft(footer, layout.FooterRectDip.Left * scale);
            Canvas.SetTop(footer, (layout.FooterRectDip.Top + 4) * scale);
            sheetCanvas.Children.Add(footer);
        }

        Canvas.SetLeft(paperBorder, sheetLeft);
        Canvas.SetTop(paperBorder, sheetTop);
        PreviewCanvas.Children.Add(paperBorder);

        // Paper dimension readout below the sheet
        var readout = new TextBlock
        {
            Text = $"{layout.PageWidthMm:0.#} × {layout.PageHeightMm:0.#} mm ({(layout.IsLandscape ? "Landscape" : "Portrait")})",
            FontSize = 11,
            Foreground = TryFindResource("TextMutedBrush") as Brush ?? Brushes.Gray,
            Width = sheetW,
            TextAlignment = TextAlignment.Center
        };
        Canvas.SetLeft(readout, sheetLeft);
        Canvas.SetTop(readout, sheetTop + sheetH + 10);
        PreviewCanvas.Children.Add(readout);
    }

    private static SolidColorBrush ParseBrush(string hex, Color fallback)
    {
        try
        {
            if (ColorConverter.ConvertFromString(hex) is Color c)
                return new SolidColorBrush(c);
        }
        catch
        {
        }
        return new SolidColorBrush(fallback);
    }
}

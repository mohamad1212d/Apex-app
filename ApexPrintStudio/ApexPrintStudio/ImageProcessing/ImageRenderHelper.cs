using System.Windows.Media.Imaging;
using SkiaSharp;

namespace ApexPrintStudio.ImageProcessing;

public static class ImageRenderHelper
{
    private static readonly float[] GrayscaleColorMatrix =
    [
        0.2126f, 0.7152f, 0.0722f, 0, 0,
        0.2126f, 0.7152f, 0.0722f, 0, 0,
        0.2126f, 0.7152f, 0.0722f, 0, 0,
        0,       0,       0,       1, 0
    ];

    /// <summary>
    /// Rotates and optionally converts an image to grayscale using high-quality SkiaSharp processing.
    /// Returns a frozen WPF BitmapSource suitable for preview or XPS print rendering.
    /// </summary>
    public static BitmapSource RenderProcessedBitmap(
        SKBitmap source,
        int rotationDegrees,
        bool grayscale,
        int? targetMaxPx = null)
    {
        var normalized = ((rotationDegrees % 360) + 360) % 360;
        bool swapAxes = normalized is 90 or 270;

        int baseW = swapAxes ? source.Height : source.Width;
        int baseH = swapAxes ? source.Width : source.Height;

        double scale = 1.0;
        if (targetMaxPx.HasValue && (baseW > targetMaxPx.Value || baseH > targetMaxPx.Value))
        {
            scale = Math.Min((double)targetMaxPx.Value / baseW, (double)targetMaxPx.Value / baseH);
        }

        int outW = Math.Max(1, (int)Math.Round(baseW * scale));
        int outH = Math.Max(1, (int)Math.Round(baseH * scale));

        using var output = new SKBitmap(new SKImageInfo(outW, outH, SKColorType.Bgra8888, SKAlphaType.Premul));
        using var canvas = new SKCanvas(output);
        canvas.Clear(SKColors.White);

        canvas.Translate(outW / 2f, outH / 2f);
        canvas.RotateDegrees(normalized);
        canvas.Scale((float)scale);

        using var paint = new SKPaint { IsAntialias = true };
        if (grayscale)
        {
            paint.ColorFilter = SKColorFilter.CreateColorMatrix(GrayscaleColorMatrix);
        }

        var destRect = new SKRect(
            -source.Width / 2f,
            -source.Height / 2f,
            source.Width / 2f,
            source.Height / 2f);

        using var skImage = SKImage.FromBitmap(source);
        canvas.DrawImage(skImage, destRect, new SKSamplingOptions(SKCubicResampler.Mitchell), paint);
        canvas.Flush();

        return ImageLoaderService.ToFrozenBitmapSource(output);
    }
}

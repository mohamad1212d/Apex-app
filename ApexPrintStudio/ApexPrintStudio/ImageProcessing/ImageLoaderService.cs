using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ApexPrintStudio.Models;
using SkiaSharp;

namespace ApexPrintStudio.ImageProcessing;

public sealed class ImageLoaderService
{
    public static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".bmp", ".tif", ".tiff", ".webp"
    };

    private static readonly SKSamplingOptions HighQualitySampling =
        new(SKCubicResampler.Mitchell);

    public static bool IsSupportedImageFile(string path)
    {
        var ext = Path.GetExtension(path);
        return !string.IsNullOrEmpty(ext) && SupportedExtensions.Contains(ext);
    }

    public static IReadOnlyList<string> CollectSupportedFiles(IEnumerable<string> paths, bool recurseFolders = true)
    {
        var results = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var path in paths)
        {
            if (File.Exists(path) && IsSupportedImageFile(path))
            {
                var full = Path.GetFullPath(path);
                if (seen.Add(full)) results.Add(full);
            }
            else if (Directory.Exists(path))
            {
                var option = recurseFolders ? SearchOption.AllDirectories : SearchOption.TopDirectoryOnly;
                try
                {
                    foreach (var file in Directory.EnumerateFiles(path, "*.*", option))
                    {
                        if (!IsSupportedImageFile(file)) continue;
                        var full = Path.GetFullPath(file);
                        if (seen.Add(full)) results.Add(full);
                    }
                }
                catch
                {
                    // Skip inaccessible subdirectories cleanly.
                }
            }
        }

        return results;
    }

    /// <summary>
    /// Reads image metadata and builds a memory-safe frozen thumbnail off the UI thread.
    /// Applies EXIF orientation correction so portraits always display upright.
    /// </summary>
    public Task PopulateMetadataAndThumbnailAsync(
        ImageItem item,
        int maxThumbnailPx = 280,
        CancellationToken cancellationToken = default)
    {
        return Task.Run(() =>
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                using var stream = File.OpenRead(item.FilePath);
                using var codec = SKCodec.Create(stream)
                    ?? throw new InvalidDataException($"Unsupported or corrupted image file: {item.FileName}");

                var rawInfo = codec.Info;
                var origin = codec.EncodedOrigin;
                item.ExifOrientation = (int)origin;

                bool swapsAxes = origin is SKEncodedOrigin.LeftTop
                    or SKEncodedOrigin.RightTop
                    or SKEncodedOrigin.RightBottom
                    or SKEncodedOrigin.LeftBottom;

                item.PixelWidth = swapsAxes ? rawInfo.Height : rawInfo.Width;
                item.PixelHeight = swapsAxes ? rawInfo.Width : rawInfo.Height;

                // Read embedded DPI when available via WIC fallback for accurate Original Size printing.
                TryPopulateDpi(item);

                // Decode directly into a compact bitmap for low RAM overhead.
                using var sourceBitmap = SKBitmap.Decode(codec);
                if (sourceBitmap is null)
                    throw new InvalidDataException($"Failed to decode image pixels: {item.FileName}");

                using var oriented = ApplyEncodedOrigin(sourceBitmap, origin);
                using var thumb = CreateResizedBitmap(oriented, maxThumbnailPx);

                var wpfBitmap = ToFrozenBitmapSource(thumb);
                item.Thumbnail = wpfBitmap;
                item.LoadError = null;
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                item.LoadError = ex.Message;
            }
            finally
            {
                item.IsLoading = false;
            }
        }, cancellationToken);
    }

    /// <summary>
    /// Decodes a high-resolution oriented bitmap for inspection or physical printing.
    /// Caller owns the returned SKBitmap and must dispose it promptly.
    /// </summary>
    public SKBitmap DecodeOrientedBitmap(string filePath, int? maxDimensionPx = null)
    {
        using var stream = File.OpenRead(filePath);
        using var codec = SKCodec.Create(stream)
            ?? throw new InvalidDataException($"Could not open image codec for '{Path.GetFileName(filePath)}'.");

        var origin = codec.EncodedOrigin;
        var decoded = SKBitmap.Decode(codec)
            ?? throw new InvalidDataException($"Could not decode bitmap for '{Path.GetFileName(filePath)}'.");

        var oriented = ApplyEncodedOrigin(decoded, origin);
        if (!ReferenceEquals(oriented, decoded))
            decoded.Dispose();

        if (maxDimensionPx.HasValue && (oriented.Width > maxDimensionPx.Value || oriented.Height > maxDimensionPx.Value))
        {
            var resized = CreateResizedBitmap(oriented, maxDimensionPx.Value);
            oriented.Dispose();
            return resized;
        }

        return oriented;
    }

    public static SKBitmap CreateResizedBitmap(SKBitmap source, int maxDimensionPx)
    {
        if (source.Width <= maxDimensionPx && source.Height <= maxDimensionPx)
            return source.Copy();

        double scale = Math.Min((double)maxDimensionPx / source.Width, (double)maxDimensionPx / source.Height);
        int targetW = Math.Max(1, (int)Math.Round(source.Width * scale));
        int targetH = Math.Max(1, (int)Math.Round(source.Height * scale));

        var targetInfo = new SKImageInfo(targetW, targetH, SKColorType.Bgra8888, SKAlphaType.Premul);
        var resized = source.Resize(targetInfo, HighQualitySampling);
        return resized ?? source.Copy();
    }

    public static SKBitmap ApplyEncodedOrigin(SKBitmap bitmap, SKEncodedOrigin origin)
    {
        if (origin == SKEncodedOrigin.TopLeft || origin == SKEncodedOrigin.Default)
            return bitmap;

        bool swapsAxes = origin is SKEncodedOrigin.LeftTop
            or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom
            or SKEncodedOrigin.LeftBottom;

        int targetW = swapsAxes ? bitmap.Height : bitmap.Width;
        int targetH = swapsAxes ? bitmap.Width : bitmap.Height;
        var rotated = new SKBitmap(new SKImageInfo(targetW, targetH, SKColorType.Bgra8888, SKAlphaType.Premul));

        using var canvas = new SKCanvas(rotated);
        switch (origin)
        {
            case SKEncodedOrigin.TopRight:
                canvas.Scale(-1, 1, targetW / 2f, targetH / 2f);
                break;
            case SKEncodedOrigin.BottomRight:
                canvas.RotateDegrees(180, targetW / 2f, targetH / 2f);
                break;
            case SKEncodedOrigin.BottomLeft:
                canvas.Scale(1, -1, targetW / 2f, targetH / 2f);
                break;
            case SKEncodedOrigin.LeftTop:
                canvas.RotateDegrees(90, targetW / 2f, targetH / 2f);
                canvas.Scale(-1, 1);
                break;
            case SKEncodedOrigin.RightTop:
                canvas.Translate(targetW, 0);
                canvas.RotateDegrees(90);
                break;
            case SKEncodedOrigin.RightBottom:
                canvas.RotateDegrees(270, targetW / 2f, targetH / 2f);
                canvas.Scale(-1, 1);
                break;
            case SKEncodedOrigin.LeftBottom:
                canvas.Translate(0, targetH);
                canvas.RotateDegrees(270);
                break;
        }

        canvas.DrawBitmap(bitmap, 0, 0);
        return rotated;
    }

    public static BitmapSource ToFrozenBitmapSource(SKBitmap skBitmap)
    {
        using var converted = skBitmap.ColorType == SKColorType.Bgra8888 && skBitmap.AlphaType == SKAlphaType.Premul
            ? skBitmap.Copy()
            : skBitmap.Copy(SKColorType.Bgra8888);

        var pixels = converted.GetPixelSpan();
        int stride = converted.RowBytes;
        var buffer = pixels.ToArray();

        var source = BitmapSource.Create(
            converted.Width,
            converted.Height,
            96,
            96,
            PixelFormats.Pbgra32,
            null,
            buffer,
            stride);
        source.Freeze();
        return source;
    }

    private static void TryPopulateDpi(ImageItem item)
    {
        try
        {
            using var fs = File.OpenRead(item.FilePath);
            var decoder = BitmapDecoder.Create(
                fs,
                BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile,
                BitmapCacheOption.None);

            if (decoder.Frames.Count > 0)
            {
                var frame = decoder.Frames[0];
                item.DpiX = frame.DpiX > 10 ? frame.DpiX : 96.0;
                item.DpiY = frame.DpiY > 10 ? frame.DpiY : 96.0;
            }
        }
        catch
        {
            item.DpiX = 96.0;
            item.DpiY = 96.0;
        }
    }
}

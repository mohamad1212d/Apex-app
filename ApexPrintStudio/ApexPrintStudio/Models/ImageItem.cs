using System.IO;
using System.Windows.Media.Imaging;
using ApexPrintStudio.Helpers;

namespace ApexPrintStudio.Models;

public sealed class ImageItem : ObservableObject, IDisposable
{
    private BitmapSource? _thumbnail;
    private int _rotationDegrees;
    private string _caption = string.Empty;
    private bool _isSelected;
    private bool _isLoading = true;
    private string? _loadError;
    private bool _disposed;

    public ImageItem(string filePath)
    {
        FilePath = filePath;
        FileName = Path.GetFileName(filePath);
        try
        {
            var info = new FileInfo(filePath);
            FileSizeBytes = info.Exists ? info.Length : 0;
            FileDate = info.Exists ? info.LastWriteTime : DateTime.Now;
        }
        catch
        {
            FileDate = DateTime.Now;
        }
    }

    public string Id { get; } = Guid.NewGuid().ToString("N");
    public string FilePath { get; }
    public string FileName { get; }
    public long FileSizeBytes { get; }
    public DateTime FileDate { get; }

    public int PixelWidth { get; set; }
    public int PixelHeight { get; set; }
    public double DpiX { get; set; } = 96.0;
    public double DpiY { get; set; } = 96.0;
    public int ExifOrientation { get; set; } = 1;

    public BitmapSource? Thumbnail
    {
        get => _thumbnail;
        set => SetProperty(ref _thumbnail, value);
    }

    public int RotationDegrees
    {
        get => _rotationDegrees;
        set
        {
            var normalized = ((value % 360) + 360) % 360;
            if (SetProperty(ref _rotationDegrees, normalized))
            {
                OnPropertyChanged(nameof(EffectiveWidth));
                OnPropertyChanged(nameof(EffectiveHeight));
                OnPropertyChanged(nameof(AspectRatioLabel));
                OnPropertyChanged(nameof(IsLandscape));
            }
        }
    }

    public string Caption
    {
        get => _caption;
        set => SetProperty(ref _caption, value);
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public bool IsLoading
    {
        get => _isLoading;
        set => SetProperty(ref _isLoading, value);
    }

    public string? LoadError
    {
        get => _loadError;
        set => SetProperty(ref _loadError, value);
    }

    public int EffectiveWidth => RotationDegrees % 180 == 0 ? PixelWidth : PixelHeight;
    public int EffectiveHeight => RotationDegrees % 180 == 0 ? PixelHeight : PixelWidth;
    public bool IsLandscape => EffectiveWidth >= EffectiveHeight;

    public string DimensionsLabel => PixelWidth > 0 && PixelHeight > 0
        ? $"{PixelWidth} × {PixelHeight} px"
        : "Loading…";

    public string FileSizeLabel
    {
        get
        {
            if (FileSizeBytes < 1024) return $"{FileSizeBytes} B";
            if (FileSizeBytes < 1024 * 1024) return $"{FileSizeBytes / 1024.0:0.0} KB";
            return $"{FileSizeBytes / (1024.0 * 1024.0):0.0} MB";
        }
    }

    public string AspectRatioLabel
    {
        get
        {
            if (EffectiveWidth <= 0 || EffectiveHeight <= 0) return "—";
            int gcd = Gcd(EffectiveWidth, EffectiveHeight);
            int rw = EffectiveWidth / gcd;
            int rh = EffectiveHeight / gcd;
            if (rw > 30 || rh > 30)
            {
                return $"{(double)EffectiveWidth / EffectiveHeight:0.00}:1";
            }
            return $"{rw}:{rh}";
        }
    }

    public void NotifyMetadataChanged()
    {
        OnPropertyChanged(nameof(DimensionsLabel));
        OnPropertyChanged(nameof(EffectiveWidth));
        OnPropertyChanged(nameof(EffectiveHeight));
        OnPropertyChanged(nameof(AspectRatioLabel));
        OnPropertyChanged(nameof(IsLandscape));
    }

    private static int Gcd(int a, int b)
    {
        while (b != 0)
        {
            int t = b;
            b = a % b;
            a = t;
        }
        return a == 0 ? 1 : a;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _thumbnail = null;
    }
}

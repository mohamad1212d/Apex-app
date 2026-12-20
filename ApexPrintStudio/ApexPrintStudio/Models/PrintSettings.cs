using ApexPrintStudio.Helpers;

namespace ApexPrintStudio.Models;

public sealed class PrintSettings : ObservableObject
{
    private string _paperSizeId = "A4";
    private double _customPaperWidthMm = 210;
    private double _customPaperHeightMm = 297;
    private PrintOrientationMode _orientation = PrintOrientationMode.Portrait;
    private PrintColorMode _colorMode = PrintColorMode.Color;
    private PrintQualityOption _quality = PrintQualityOption.High;
    private int _copies = 1;
    private double _marginTopMm = 10;
    private double _marginBottomMm = 10;
    private double _marginLeftMm = 10;
    private double _marginRightMm = 10;
    private ImageScaleMode _scaleMode = ImageScaleMode.FitToPage;
    private double _customImageWidthMm = 150;
    private double _customImageHeightMm = 100;
    private bool _centerImage = true;
    private bool _preserveAspectRatio = true;
    private LayoutMode _layoutMode = LayoutMode.OnePerPage;
    private int _customColumns = 2;
    private int _customRows = 2;
    private double _imageSpacingMm = 6;
    private bool _showBorder;
    private double _borderThicknessPt = 1.0;
    private string _borderColorHex = "#CBD5E1";
    private bool _showCaption;
    private bool _showFileName;
    private bool _showFileDate;
    private bool _showPageNumbers;
    private bool _autoRotateToFit = true;

    public string PaperSizeId
    {
        get => _paperSizeId;
        set => SetProperty(ref _paperSizeId, value);
    }

    public double CustomPaperWidthMm
    {
        get => _customPaperWidthMm;
        set => SetProperty(ref _customPaperWidthMm, Math.Clamp(value, 25, 1200));
    }

    public double CustomPaperHeightMm
    {
        get => _customPaperHeightMm;
        set => SetProperty(ref _customPaperHeightMm, Math.Clamp(value, 25, 1600));
    }

    public PrintOrientationMode Orientation
    {
        get => _orientation;
        set => SetProperty(ref _orientation, value);
    }

    public PrintColorMode ColorMode
    {
        get => _colorMode;
        set => SetProperty(ref _colorMode, value);
    }

    public PrintQualityOption Quality
    {
        get => _quality;
        set => SetProperty(ref _quality, value);
    }

    public int Copies
    {
        get => _copies;
        set => SetProperty(ref _copies, Math.Clamp(value, 1, 999));
    }

    public double MarginTopMm
    {
        get => _marginTopMm;
        set => SetProperty(ref _marginTopMm, Math.Clamp(value, 0, 100));
    }

    public double MarginBottomMm
    {
        get => _marginBottomMm;
        set => SetProperty(ref _marginBottomMm, Math.Clamp(value, 0, 100));
    }

    public double MarginLeftMm
    {
        get => _marginLeftMm;
        set => SetProperty(ref _marginLeftMm, Math.Clamp(value, 0, 100));
    }

    public double MarginRightMm
    {
        get => _marginRightMm;
        set => SetProperty(ref _marginRightMm, Math.Clamp(value, 0, 100));
    }

    public ImageScaleMode ScaleMode
    {
        get => _scaleMode;
        set => SetProperty(ref _scaleMode, value);
    }

    public double CustomImageWidthMm
    {
        get => _customImageWidthMm;
        set => SetProperty(ref _customImageWidthMm, Math.Clamp(value, 5, 1200));
    }

    public double CustomImageHeightMm
    {
        get => _customImageHeightMm;
        set => SetProperty(ref _customImageHeightMm, Math.Clamp(value, 5, 1200));
    }

    public bool CenterImage
    {
        get => _centerImage;
        set => SetProperty(ref _centerImage, value);
    }

    public bool PreserveAspectRatio
    {
        get => _preserveAspectRatio;
        set => SetProperty(ref _preserveAspectRatio, value);
    }

    public LayoutMode LayoutMode
    {
        get => _layoutMode;
        set => SetProperty(ref _layoutMode, value);
    }

    public int CustomColumns
    {
        get => _customColumns;
        set => SetProperty(ref _customColumns, Math.Clamp(value, 1, 10));
    }

    public int CustomRows
    {
        get => _customRows;
        set => SetProperty(ref _customRows, Math.Clamp(value, 1, 10));
    }

    public double ImageSpacingMm
    {
        get => _imageSpacingMm;
        set => SetProperty(ref _imageSpacingMm, Math.Clamp(value, 0, 50));
    }

    public bool ShowBorder
    {
        get => _showBorder;
        set => SetProperty(ref _showBorder, value);
    }

    public double BorderThicknessPt
    {
        get => _borderThicknessPt;
        set => SetProperty(ref _borderThicknessPt, Math.Clamp(value, 0.25, 12));
    }

    public string BorderColorHex
    {
        get => _borderColorHex;
        set => SetProperty(ref _borderColorHex, value);
    }

    public bool ShowCaption
    {
        get => _showCaption;
        set => SetProperty(ref _showCaption, value);
    }

    public bool ShowFileName
    {
        get => _showFileName;
        set => SetProperty(ref _showFileName, value);
    }

    public bool ShowFileDate
    {
        get => _showFileDate;
        set => SetProperty(ref _showFileDate, value);
    }

    public bool ShowPageNumbers
    {
        get => _showPageNumbers;
        set => SetProperty(ref _showPageNumbers, value);
    }

    public bool AutoRotateToFit
    {
        get => _autoRotateToFit;
        set => SetProperty(ref _autoRotateToFit, value);
    }

    public PrintSettings Clone() => new()
    {
        PaperSizeId = PaperSizeId,
        CustomPaperWidthMm = CustomPaperWidthMm,
        CustomPaperHeightMm = CustomPaperHeightMm,
        Orientation = Orientation,
        ColorMode = ColorMode,
        Quality = Quality,
        Copies = Copies,
        MarginTopMm = MarginTopMm,
        MarginBottomMm = MarginBottomMm,
        MarginLeftMm = MarginLeftMm,
        MarginRightMm = MarginRightMm,
        ScaleMode = ScaleMode,
        CustomImageWidthMm = CustomImageWidthMm,
        CustomImageHeightMm = CustomImageHeightMm,
        CenterImage = CenterImage,
        PreserveAspectRatio = PreserveAspectRatio,
        LayoutMode = LayoutMode,
        CustomColumns = CustomColumns,
        CustomRows = CustomRows,
        ImageSpacingMm = ImageSpacingMm,
        ShowBorder = ShowBorder,
        BorderThicknessPt = BorderThicknessPt,
        BorderColorHex = BorderColorHex,
        ShowCaption = ShowCaption,
        ShowFileName = ShowFileName,
        ShowFileDate = ShowFileDate,
        ShowPageNumbers = ShowPageNumbers,
        AutoRotateToFit = AutoRotateToFit
    };

    public void CopyFrom(PrintSettings source)
    {
        PaperSizeId = source.PaperSizeId;
        CustomPaperWidthMm = source.CustomPaperWidthMm;
        CustomPaperHeightMm = source.CustomPaperHeightMm;
        Orientation = source.Orientation;
        ColorMode = source.ColorMode;
        Quality = source.Quality;
        Copies = source.Copies;
        MarginTopMm = source.MarginTopMm;
        MarginBottomMm = source.MarginBottomMm;
        MarginLeftMm = source.MarginLeftMm;
        MarginRightMm = source.MarginRightMm;
        ScaleMode = source.ScaleMode;
        CustomImageWidthMm = source.CustomImageWidthMm;
        CustomImageHeightMm = source.CustomImageHeightMm;
        CenterImage = source.CenterImage;
        PreserveAspectRatio = source.PreserveAspectRatio;
        LayoutMode = source.LayoutMode;
        CustomColumns = source.CustomColumns;
        CustomRows = source.CustomRows;
        ImageSpacingMm = source.ImageSpacingMm;
        ShowBorder = source.ShowBorder;
        BorderThicknessPt = source.BorderThicknessPt;
        BorderColorHex = source.BorderColorHex;
        ShowCaption = source.ShowCaption;
        ShowFileName = source.ShowFileName;
        ShowFileDate = source.ShowFileDate;
        ShowPageNumbers = source.ShowPageNumbers;
        AutoRotateToFit = source.AutoRotateToFit;
    }
}

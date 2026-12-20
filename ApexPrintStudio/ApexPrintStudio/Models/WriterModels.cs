using System.IO;
using System.Windows;
using System.Windows.Documents;
using ApexPrintStudio.Helpers;

namespace ApexPrintStudio.Models;

public enum WriterRibbonTab
{
    Home,
    Insert,
    Layout,
    View,
    Export
}

public enum WriterPaperSize
{
    A4,
    A3,
    A5,
    Letter,
    Legal
}

public enum WriterOrientation
{
    Portrait,
    Landscape
}

public enum WriterCanvasMode
{
    SplitView,
    PageEditor,
    PrintLayout
}

public static class WriterPaperHelper
{
    public static (double WidthMm, double HeightMm) GetSizeMm(WriterPaperSize size, WriterOrientation orientation)
    {
        var (w, h) = size switch
        {
            WriterPaperSize.A4 => (210.0, 297.0),
            WriterPaperSize.A3 => (297.0, 420.0),
            WriterPaperSize.A5 => (148.0, 210.0),
            WriterPaperSize.Letter => (215.9, 279.4),
            WriterPaperSize.Legal => (215.9, 355.6),
            _ => (210.0, 297.0)
        };

        return orientation == WriterOrientation.Landscape
            ? (Math.Max(w, h), Math.Min(w, h))
            : (Math.Min(w, h), Math.Max(w, h));
    }
}

public sealed class WriterDocumentMetadata : ObservableObject
{
    private string _title = "Untitled Document";
    private string _author = Environment.UserName;
    private string _subject = string.Empty;
    private string _keywords = string.Empty;

    public string Title
    {
        get => _title;
        set => SetProperty(ref _title, value);
    }

    public string Author
    {
        get => _author;
        set => SetProperty(ref _author, value);
    }

    public string Subject
    {
        get => _subject;
        set => SetProperty(ref _subject, value);
    }

    public string Keywords
    {
        get => _keywords;
        set => SetProperty(ref _keywords, value);
    }

    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public DateTime ModifiedUtc { get; set; } = DateTime.UtcNow;
}

public sealed class WriterPageLayout : ObservableObject
{
    private WriterPaperSize _paperSize = WriterPaperSize.A4;
    private WriterOrientation _orientation = WriterOrientation.Portrait;
    private double _marginTopMm = 20;
    private double _marginBottomMm = 20;
    private double _marginLeftMm = 22;
    private double _marginRightMm = 22;
    private string _headerText = string.Empty;
    private string _footerText = string.Empty;
    private bool _showPageNumbers = true;
    private double _defaultLineSpacing = 1.25;
    private double _defaultParagraphSpacingPt = 8;

    public WriterPaperSize PaperSize
    {
        get => _paperSize;
        set
        {
            if (SetProperty(ref _paperSize, value))
            {
                OnPropertyChanged(nameof(PageWidthMm));
                OnPropertyChanged(nameof(PageHeightMm));
                OnPropertyChanged(nameof(PageSizeSummary));
            }
        }
    }

    public WriterOrientation Orientation
    {
        get => _orientation;
        set
        {
            if (SetProperty(ref _orientation, value))
            {
                OnPropertyChanged(nameof(PageWidthMm));
                OnPropertyChanged(nameof(PageHeightMm));
                OnPropertyChanged(nameof(PageSizeSummary));
            }
        }
    }

    public double MarginTopMm
    {
        get => _marginTopMm;
        set => SetProperty(ref _marginTopMm, Math.Clamp(value, 5, 80));
    }

    public double MarginBottomMm
    {
        get => _marginBottomMm;
        set => SetProperty(ref _marginBottomMm, Math.Clamp(value, 5, 80));
    }

    public double MarginLeftMm
    {
        get => _marginLeftMm;
        set => SetProperty(ref _marginLeftMm, Math.Clamp(value, 5, 80));
    }

    public double MarginRightMm
    {
        get => _marginRightMm;
        set => SetProperty(ref _marginRightMm, Math.Clamp(value, 5, 80));
    }

    public string HeaderText
    {
        get => _headerText;
        set => SetProperty(ref _headerText, value);
    }

    public string FooterText
    {
        get => _footerText;
        set => SetProperty(ref _footerText, value);
    }

    public bool ShowPageNumbers
    {
        get => _showPageNumbers;
        set => SetProperty(ref _showPageNumbers, value);
    }

    public double DefaultLineSpacing
    {
        get => _defaultLineSpacing;
        set => SetProperty(ref _defaultLineSpacing, Math.Clamp(value, 1.0, 3.0));
    }

    public double DefaultParagraphSpacingPt
    {
        get => _defaultParagraphSpacingPt;
        set => SetProperty(ref _defaultParagraphSpacingPt, Math.Clamp(value, 0, 48));
    }

    public double PageWidthMm => WriterPaperHelper.GetSizeMm(PaperSize, Orientation).WidthMm;
    public double PageHeightMm => WriterPaperHelper.GetSizeMm(PaperSize, Orientation).HeightMm;
    public string PageSizeSummary => $"{PaperSize} · {Orientation} ({PageWidthMm:0.#} × {PageHeightMm:0.#} mm)";

    public void ApplyToFlowDocument(FlowDocument doc)
    {
        doc.PageWidth = UnitConverter.MmToDip(PageWidthMm);
        doc.PageHeight = UnitConverter.MmToDip(PageHeightMm);
        doc.PagePadding = new Thickness(
            UnitConverter.MmToDip(MarginLeftMm),
            UnitConverter.MmToDip(MarginTopMm),
            UnitConverter.MmToDip(MarginRightMm),
            UnitConverter.MmToDip(MarginBottomMm));
        doc.ColumnWidth = double.PositiveInfinity;
    }

    public WriterPageLayout Clone() => new()
    {
        PaperSize = PaperSize,
        Orientation = Orientation,
        MarginTopMm = MarginTopMm,
        MarginBottomMm = MarginBottomMm,
        MarginLeftMm = MarginLeftMm,
        MarginRightMm = MarginRightMm,
        HeaderText = HeaderText,
        FooterText = FooterText,
        ShowPageNumbers = ShowPageNumbers,
        DefaultLineSpacing = DefaultLineSpacing,
        DefaultParagraphSpacingPt = DefaultParagraphSpacingPt
    };
}

public sealed class WriterDocumentTab : ObservableObject
{
    private string? _filePath;
    private string _displayName = "Document 1";
    private bool _isDirty;
    private int _wordCount;
    private int _characterCount;
    private int _estimatedPageCount = 1;
    private double _zoomLevel = 1.0;

    public WriterDocumentTab(FlowDocument document, string displayName = "Document 1")
    {
        Document = document;
        _displayName = displayName;
        Metadata.Title = displayName;
        Layout.ApplyToFlowDocument(Document);
        Layout.PropertyChanged += (_, _) =>
        {
            Layout.ApplyToFlowDocument(Document);
            IsDirty = true;
            OnPropertyChanged(nameof(LayoutSummary));
        };
    }

    public string Id { get; } = Guid.NewGuid().ToString("N");
    public FlowDocument Document { get; }
    public WriterDocumentMetadata Metadata { get; } = new();
    public WriterPageLayout Layout { get; } = new();

    public string? FilePath
    {
        get => _filePath;
        set
        {
            if (SetProperty(ref _filePath, value))
            {
                if (!string.IsNullOrWhiteSpace(value))
                    DisplayName = Path.GetFileNameWithoutExtension(value);
                OnPropertyChanged(nameof(FileFormatLabel));
            }
        }
    }

    public string DisplayName
    {
        get => _displayName;
        set
        {
            if (SetProperty(ref _displayName, value))
                OnPropertyChanged(nameof(TabHeader));
        }
    }

    public bool IsDirty
    {
        get => _isDirty;
        set
        {
            if (SetProperty(ref _isDirty, value))
                OnPropertyChanged(nameof(TabHeader));
        }
    }

    public string TabHeader => IsDirty ? $"{DisplayName} *" : DisplayName;

    public string FileFormatLabel => string.IsNullOrWhiteSpace(FilePath)
        ? "Unsaved (.apxdoc)"
        : Path.GetExtension(FilePath).ToUpperInvariant().TrimStart('.');

    public int WordCount
    {
        get => _wordCount;
        set => SetProperty(ref _wordCount, value);
    }

    public int CharacterCount
    {
        get => _characterCount;
        set => SetProperty(ref _characterCount, value);
    }

    public int EstimatedPageCount
    {
        get => _estimatedPageCount;
        set => SetProperty(ref _estimatedPageCount, Math.Max(1, value));
    }

    public double ZoomLevel
    {
        get => _zoomLevel;
        set
        {
            if (SetProperty(ref _zoomLevel, Math.Clamp(value, 0.5, 2.5)))
                OnPropertyChanged(nameof(ZoomLabel));
        }
    }

    public string ZoomLabel => $"{Math.Round(ZoomLevel * 100)}%";
    public string LayoutSummary => Layout.PageSizeSummary;

    public void RefreshCounts()
    {
        var text = new TextRange(Document.ContentStart, Document.ContentEnd).Text ?? string.Empty;
        var trimmed = text.Trim();
        CharacterCount = trimmed.Length;
        WordCount = string.IsNullOrWhiteSpace(trimmed)
            ? 0
            : trimmed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

        double lineHeightDip = Math.Max(14, 11.0 * (96.0 / 72.0) * Layout.DefaultLineSpacing);
        double usableH = Math.Max(80, UnitConverter.MmToDip(Layout.PageHeightMm - Layout.MarginTopMm - Layout.MarginBottomMm));
        int linesPerPage = Math.Max(1, (int)Math.Floor(usableH / lineHeightDip));

        int totalLines = 0;
        foreach (var block in Document.Blocks)
        {
            if (block is Paragraph p)
            {
                var pText = new TextRange(p.ContentStart, p.ContentEnd).Text ?? string.Empty;
                int wrapped = Math.Max(1, (int)Math.Ceiling(Math.Max(1, pText.Length) / 78.0));
                totalLines += wrapped;
            }
            else if (block is List list)
            {
                totalLines += Math.Max(1, list.ListItems.Count);
            }
            else
            {
                totalLines += 2;
            }
        }

        EstimatedPageCount = Math.Max(1, (int)Math.Ceiling((double)Math.Max(1, totalLines) / linesPerPage));
    }
}

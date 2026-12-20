using System.Windows;

namespace ApexPrintStudio.Writer.Models;

/// <summary>
/// Thread-safe intermediate document representation (IR) shared between
/// the WPF FlowDocument editor, SkiaSharp PDF exporter, and OpenXML DOCX exporter.
/// </summary>
public sealed class WriterDocSnapshot
{
    public string Title { get; init; } = "Untitled Document";
    public string Author { get; init; } = string.Empty;
    public string Subject { get; init; } = string.Empty;
    public string Keywords { get; init; } = string.Empty;
    public DateTime CreatedUtc { get; init; } = DateTime.UtcNow;
    public DateTime ModifiedUtc { get; init; } = DateTime.UtcNow;
    public List<WriterDocBlock> Blocks { get; init; } = [];
}

public abstract class WriterDocBlock
{
    public bool BreakPageBefore { get; init; }
}

public sealed class WriterParagraphBlock : WriterDocBlock
{
    public TextAlignment Alignment { get; init; } = TextAlignment.Left;
    public float SpacingBeforePt { get; init; }
    public float SpacingAfterPt { get; init; } = 8f;
    public float LineSpacingMultiplier { get; init; } = 1.25f;
    public int HeadingLevel { get; init; } // 0 = body text, 1..6 = Heading 1..6
    public bool IsHorizontalRule { get; init; }
    public bool IsListItem { get; init; }
    public bool IsNumberedList { get; init; }
    public int ListIndex { get; init; }
    public float LeftIndentPt { get; init; }
    public List<WriterInlineRun> Runs { get; init; } = [];
}

public sealed class WriterInlineRun
{
    public string Text { get; init; } = string.Empty;
    public bool IsLineBreak { get; init; }
    public string FontFamily { get; init; } = "Segoe UI";
    public float FontSizePt { get; init; } = 11f;
    public bool Bold { get; init; }
    public bool Italic { get; init; }
    public bool Underline { get; init; }
    public bool Strikethrough { get; init; }
    public string TextColorHex { get; init; } = "#111827";
    public string? HighlightColorHex { get; init; }
}

public sealed class WriterTableBlock : WriterDocBlock
{
    public List<float> ColumnWeights { get; init; } = [];
    public string BorderColorHex { get; init; } = "#CBD5E1";
    public float BorderThicknessPt { get; init; } = 0.75f;
    public float SpacingAfterPt { get; init; } = 10f;
    public List<WriterTableRow> Rows { get; init; } = [];
}

public sealed class WriterTableRow
{
    public bool IsHeaderRow { get; init; }
    public List<WriterTableCell> Cells { get; init; } = [];
}

public sealed class WriterTableCell
{
    public int ColumnSpan { get; init; } = 1;
    public int RowSpan { get; init; } = 1;
    public string? BackgroundHex { get; init; }
    public string BorderColorHex { get; init; } = "#CBD5E1";
    public float BorderThicknessPt { get; init; } = 0.5f;
    public float PaddingTopPt { get; init; } = 4f;
    public float PaddingBottomPt { get; init; } = 4f;
    public float PaddingLeftPt { get; init; } = 6f;
    public float PaddingRightPt { get; init; } = 6f;
    public List<WriterDocBlock> Blocks { get; init; } = [];
}

public sealed class WriterImageBlock : WriterDocBlock
{
    public required byte[] ImageBytes { get; init; }
    public string ContentType { get; init; } = "image/png";
    public int PixelWidth { get; init; }
    public int PixelHeight { get; init; }
    public float DesiredWidthPt { get; init; }
    public float DesiredHeightPt { get; init; }
    public TextAlignment Alignment { get; init; } = TextAlignment.Center;
    public float SpacingAfterPt { get; init; } = 10f;
    public string? AltText { get; init; }
}

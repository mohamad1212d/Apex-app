using System.Windows;

namespace ApexPrintStudio.Models;

/// <summary>
/// Calculated page layout in WPF Device Independent Pixels (96 DPI).
/// Shared identically by the live print preview control and the real DocumentPaginator.
/// </summary>
public sealed class PageLayoutModel
{
    public required int PageIndex { get; init; }
    public required int TotalPages { get; init; }
    public required double PageWidthDip { get; init; }
    public required double PageHeightDip { get; init; }
    public required double PageWidthMm { get; init; }
    public required double PageHeightMm { get; init; }
    public required bool IsLandscape { get; init; }
    public required Rect ContentRectDip { get; init; }
    public required Rect FooterRectDip { get; init; }
    public required IReadOnlyList<ImagePlacementModel> Placements { get; init; }
    public string? PageNumberText { get; init; }
}

public sealed class ImagePlacementModel
{
    public required ImageItem Image { get; init; }
    public required Rect CellRectDip { get; init; }
    public required Rect DrawRectDip { get; init; }
    public required Rect ClipRectDip { get; init; }
    public required int TotalRotationDegrees { get; init; }
    public required bool ShouldClip { get; init; }
    public string? LabelText { get; init; }
    public Rect LabelRectDip { get; init; }
}

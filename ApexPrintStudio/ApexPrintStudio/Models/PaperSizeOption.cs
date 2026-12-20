using System.Printing;

namespace ApexPrintStudio.Models;

public sealed class PaperSizeOption
{
    public PaperSizeOption(
        string id,
        string displayName,
        double widthMm,
        double heightMm,
        PageMediaSizeName? mediaSizeName = null,
        bool isCustom = false,
        bool isPrinterReported = false)
    {
        Id = id;
        DisplayName = displayName;
        WidthMm = widthMm;
        HeightMm = heightMm;
        MediaSizeName = mediaSizeName;
        IsCustom = isCustom;
        IsPrinterReported = isPrinterReported;
    }

    public string Id { get; }
    public string DisplayName { get; }
    public double WidthMm { get; }
    public double HeightMm { get; }
    public PageMediaSizeName? MediaSizeName { get; }
    public bool IsCustom { get; }
    public bool IsPrinterReported { get; }

    public string Subtitle => IsCustom
        ? "Custom dimensions"
        : $"{WidthMm:0.#} × {HeightMm:0.#} mm";

    public override string ToString() => IsCustom ? DisplayName : $"{DisplayName} ({WidthMm:0.#} × {HeightMm:0.#} mm)";

    public static IReadOnlyList<PaperSizeOption> StandardSizes { get; } =
    [
        new("A4", "A4", 210, 297, PageMediaSizeName.ISOA4),
        new("A3", "A3", 297, 420, PageMediaSizeName.ISOA3),
        new("A5", "A5", 148, 210, PageMediaSizeName.ISOA5),
        new("Letter", "Letter", 215.9, 279.4, PageMediaSizeName.NorthAmericaLetter),
        new("Legal", "Legal", 215.9, 355.6, PageMediaSizeName.NorthAmericaLegal),
        new("Custom", "Custom Size", 210, 297, PageMediaSizeName.Unknown, isCustom: true)
    ];
}

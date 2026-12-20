namespace ApexPrintStudio.Helpers;

public static class UnitConverter
{
    public const double MillimetersPerInch = 25.4;
    public const double WpfDipsPerInch = 96.0;
    public const double PointsPerInch = 72.0;

    public static double MmToDip(double mm) => (mm / MillimetersPerInch) * WpfDipsPerInch;
    public static double DipToMm(double dip) => (dip / WpfDipsPerInch) * MillimetersPerInch;
    public static double PointsToDip(double pt) => (pt / PointsPerInch) * WpfDipsPerInch;

    public static double PixelsToDip(int pixels, double sourceDpi)
    {
        var safeDpi = sourceDpi > 10 && !double.IsNaN(sourceDpi) ? sourceDpi : WpfDipsPerInch;
        return (pixels / safeDpi) * WpfDipsPerInch;
    }
}

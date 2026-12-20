namespace ApexPrintStudio.Models;

public sealed class PrinterInfo
{
    public required string QueueName { get; init; }
    public string FullName { get; init; } = string.Empty;
    public string DriverName { get; init; } = string.Empty;
    public string PortName { get; init; } = string.Empty;
    public string StatusText { get; init; } = "Ready";
    public bool IsDefault { get; init; }
    public bool IsAvailable { get; init; } = true;
    public bool IsNetwork { get; init; }
    public bool SupportsColor { get; init; } = true;
    public IReadOnlyList<PaperSizeOption> SupportedPaperSizes { get; init; } = PaperSizeOption.StandardSizes;
    public IReadOnlyList<PrintQualityOption> SupportedQualities { get; init; } =
        [PrintQualityOption.Draft, PrintQualityOption.Normal, PrintQualityOption.High, PrintQualityOption.Photo];

    public string DisplayLabel => IsDefault ? $"{QueueName} (Default)" : QueueName;

    public override string ToString() => DisplayLabel;
}

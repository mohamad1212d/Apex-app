namespace ApexPrintStudio.Models;

public sealed class PrintPreset
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string Name { get; set; } = "Untitled Preset";
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
    public PrintSettings Settings { get; set; } = new();

    public override string ToString() => Name;
}

public sealed class AppPersistedState
{
    public string? LastPrinterName { get; set; }
    public AppThemeMode Theme { get; set; } = AppThemeMode.Dark;
    public PrintSettings LastSettings { get; set; } = new();
    public List<PrintPreset> Presets { get; set; } = [];
}

using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using ApexPrintStudio.Models;

namespace ApexPrintStudio.Settings;

public sealed class SettingsService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly string _settingsDirectory;
    private readonly string _settingsFilePath;

    public SettingsService()
    {
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        _settingsDirectory = Path.Combine(localAppData, "ApexPrintStudio");
        _settingsFilePath = Path.Combine(_settingsDirectory, "settings.json");
    }

    public AppPersistedState Load()
    {
        try
        {
            if (!File.Exists(_settingsFilePath))
                return CreateDefaultState();

            var json = File.ReadAllText(_settingsFilePath);
            var loaded = JsonSerializer.Deserialize<AppPersistedState>(json, JsonOptions);
            return loaded ?? CreateDefaultState();
        }
        catch
        {
            return CreateDefaultState();
        }
    }

    public void Save(AppPersistedState state)
    {
        try
        {
            Directory.CreateDirectory(_settingsDirectory);
            var tempPath = _settingsFilePath + ".tmp";
            var json = JsonSerializer.Serialize(state, JsonOptions);
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, _settingsFilePath, overwrite: true);
        }
        catch
        {
            // Settings persistence should never crash the application.
        }
    }

    private static AppPersistedState CreateDefaultState() => new()
    {
        Theme = AppThemeMode.Dark,
        LastSettings = new PrintSettings(),
        Presets =
        [
            new PrintPreset
            {
                Name = "A4 Full Photo",
                Settings = new PrintSettings
                {
                    PaperSizeId = "A4",
                    Orientation = PrintOrientationMode.AutoDetect,
                    ScaleMode = ImageScaleMode.FitToPage,
                    LayoutMode = LayoutMode.OnePerPage,
                    MarginTopMm = 8,
                    MarginBottomMm = 8,
                    MarginLeftMm = 8,
                    MarginRightMm = 8,
                    Quality = PrintQualityOption.Photo,
                    CenterImage = true,
                    PreserveAspectRatio = true
                }
            },
            new PrintPreset
            {
                Name = "Contact Sheet (9-Up)",
                Settings = new PrintSettings
                {
                    PaperSizeId = "A4",
                    Orientation = PrintOrientationMode.Portrait,
                    ScaleMode = ImageScaleMode.FitToPage,
                    LayoutMode = LayoutMode.NinePerPage,
                    ImageSpacingMm = 4,
                    MarginTopMm = 10,
                    MarginBottomMm = 12,
                    MarginLeftMm = 10,
                    MarginRightMm = 10,
                    ShowFileName = true,
                    ShowPageNumbers = true,
                    ShowBorder = true
                }
            }
        ]
    };
}

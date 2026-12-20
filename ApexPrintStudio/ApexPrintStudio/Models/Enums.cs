namespace ApexPrintStudio.Models;

public enum ImageScaleMode
{
    FitToPage,
    FillPage,
    OriginalSize,
    CustomSize
}

public enum LayoutMode
{
    OnePerPage,
    TwoPerPage,
    FourPerPage,
    SixPerPage,
    NinePerPage,
    CustomGrid
}

public enum PrintOrientationMode
{
    Portrait,
    Landscape,
    AutoDetect
}

public enum PrintColorMode
{
    Color,
    Grayscale
}

public enum PrintQualityOption
{
    Draft,
    Normal,
    High,
    Photo
}

public enum AppThemeMode
{
    Dark,
    Light
}

public enum WorkspaceViewMode
{
    PrintPreview,
    ImageInspector
}

public enum AppWorkspaceMode
{
    PrintStudio,
    ApexWriter
}

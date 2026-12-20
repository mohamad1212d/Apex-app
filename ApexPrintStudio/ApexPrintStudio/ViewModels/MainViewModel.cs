using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using ApexPrintStudio.Helpers;
using ApexPrintStudio.ImageProcessing;
using ApexPrintStudio.Models;
using ApexPrintStudio.Printing;
using ApexPrintStudio.Services;
using ApexPrintStudio.Settings;
using ApexPrintStudio.Views;
using ApexPrintStudio.Writer.ViewModels;
using Microsoft.Win32;

namespace ApexPrintStudio.ViewModels;

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private readonly ImageLoaderService _imageLoader = new();
    private readonly PrinterDiscoveryService _printerDiscovery = new();
    private readonly PrintExecutionService _printExecution;
    private readonly SettingsService _settingsService = new();
    private readonly ThemeService _themeService;

    private readonly AppPersistedState _state;
    private CancellationTokenSource? _loadCts;
    private ImageItem? _selectedImage;
    private BitmapSource? _inspectorBitmap;
    private PrinterInfo? _selectedPrinter;
    private PrintPreset? _selectedPreset;
    private PaperSizeOption _selectedPaperSize;
    private int _currentPageIndex;
    private double _inspectorZoom = 1.0;
    private bool _fitInspectorToView = true;
    private WorkspaceViewMode _viewMode = WorkspaceViewMode.PrintPreview;
    private AppWorkspaceMode _workspaceMode = AppWorkspaceMode.PrintStudio;
    private bool _isLoadingPrinters;
    private bool _isImporting;
    private string _statusMessage = "Ready — drag and drop images to begin.";
    private IReadOnlyList<PageLayoutModel> _previewPages = [];
    private PageLayoutModel? _currentPageLayout;

    public MainViewModel(ThemeService themeService)
    {
        _themeService = themeService;
        _printExecution = new PrintExecutionService(_imageLoader);
        _state = _settingsService.Load();

        Settings = _state.LastSettings ?? new PrintSettings();
        Settings.PropertyChanged += OnSettingsPropertyChanged;

        Images = [];
        Images.CollectionChanged += OnImagesCollectionChanged;

        Printers = [];
        AvailablePaperSizes = new ObservableCollection<PaperSizeOption>(PaperSizeOption.StandardSizes);
        Presets = new ObservableCollection<PrintPreset>(_state.Presets);

        _selectedPaperSize = AvailablePaperSizes.FirstOrDefault(p =>
            string.Equals(p.Id, Settings.PaperSizeId, StringComparison.OrdinalIgnoreCase))
            ?? AvailablePaperSizes[0];

        _themeService.ApplyTheme(_state.Theme);

        // Initialize commands
        ImportImagesCommand = new AsyncRelayCommand(ImportImagesDialogAsync);
        ImportFolderCommand = new AsyncRelayCommand(ImportFolderDialogAsync);
        RemoveImageCommand = new RelayCommand(RemoveImage, param => param is ImageItem || SelectedImage is not null);
        ClearAllCommand = new RelayCommand(ClearAllImages, () => Images.Count > 0);
        RotateClockwiseCommand = new RelayCommand(() => RotateSelected(90), () => SelectedImage is not null);
        RotateCounterClockwiseCommand = new RelayCommand(() => RotateSelected(-90), () => SelectedImage is not null);
        AutoOrientAllCommand = new RelayCommand(AutoOrientAllImages, () => Images.Count > 0);
        PreviousPageCommand = new RelayCommand(() => CurrentPageIndex = Math.Max(0, CurrentPageIndex - 1), () => CurrentPageIndex > 0);
        NextPageCommand = new RelayCommand(() => CurrentPageIndex = Math.Min(Math.Max(0, PreviewPages.Count - 1), CurrentPageIndex + 1), () => CurrentPageIndex < PreviewPages.Count - 1);
        SwitchToPreviewCommand = new RelayCommand(() => ViewMode = WorkspaceViewMode.PrintPreview);
        SwitchToInspectorCommand = new RelayCommand(() => ViewMode = WorkspaceViewMode.ImageInspector);
        ZoomInCommand = new RelayCommand(() => { FitInspectorToView = false; InspectorZoom = Math.Min(4.0, InspectorZoom + 0.25); });
        ZoomOutCommand = new RelayCommand(() => { FitInspectorToView = false; InspectorZoom = Math.Max(0.25, InspectorZoom - 0.25); });
        FitZoomCommand = new RelayCommand(() => { FitInspectorToView = true; InspectorZoom = 1.0; });
        RefreshPrintersCommand = new AsyncRelayCommand(RefreshPrintersAsync);
        ToggleThemeCommand = new RelayCommand(ToggleTheme);
        SavePresetCommand = new RelayCommand(SaveCurrentPreset);
        LoadPresetCommand = new RelayCommand(LoadSelectedPreset, () => SelectedPreset is not null);
        DeletePresetCommand = new RelayCommand(DeleteSelectedPreset, () => SelectedPreset is not null);
        PrintCommand = new AsyncRelayCommand(ExecutePrintAsync, () => Images.Count > 0 && SelectedPrinter is not null);
        SwitchToPrintStudioCommand = new RelayCommand(() => WorkspaceMode = AppWorkspaceMode.PrintStudio);
        SwitchToWriterCommand = new RelayCommand(() => WorkspaceMode = AppWorkspaceMode.ApexWriter);

        Writer = new WriterViewModel(
            getActivePrinter: () => SelectedPrinter,
            getIsDarkTheme: () => IsDarkTheme,
            reportStatus: msg => StatusMessage = msg);

        _ = RefreshPrintersAsync();
    }

    public ObservableCollection<ImageItem> Images { get; }
    public ObservableCollection<PrinterInfo> Printers { get; }
    public ObservableCollection<PaperSizeOption> AvailablePaperSizes { get; }
    public ObservableCollection<PrintPreset> Presets { get; }
    public PrintSettings Settings { get; }

    public ICommand ImportImagesCommand { get; }
    public ICommand ImportFolderCommand { get; }
    public ICommand RemoveImageCommand { get; }
    public ICommand ClearAllCommand { get; }
    public ICommand RotateClockwiseCommand { get; }
    public ICommand RotateCounterClockwiseCommand { get; }
    public ICommand AutoOrientAllCommand { get; }
    public ICommand PreviousPageCommand { get; }
    public ICommand NextPageCommand { get; }
    public ICommand SwitchToPreviewCommand { get; }
    public ICommand SwitchToInspectorCommand { get; }
    public ICommand ZoomInCommand { get; }
    public ICommand ZoomOutCommand { get; }
    public ICommand FitZoomCommand { get; }
    public ICommand RefreshPrintersCommand { get; }
    public ICommand ToggleThemeCommand { get; }
    public ICommand SavePresetCommand { get; }
    public ICommand LoadPresetCommand { get; }
    public ICommand DeletePresetCommand { get; }
    public ICommand PrintCommand { get; }
    public ICommand SwitchToPrintStudioCommand { get; }
    public ICommand SwitchToWriterCommand { get; }
    public WriterViewModel Writer { get; }

    public IReadOnlyList<PrintOrientationMode> OrientationModes { get; } = Enum.GetValues<PrintOrientationMode>();
    public IReadOnlyList<PrintColorMode> ColorModes { get; } = Enum.GetValues<PrintColorMode>();
    public IReadOnlyList<PrintQualityOption> QualityOptions { get; } = Enum.GetValues<PrintQualityOption>();
    public IReadOnlyList<ImageScaleMode> ScaleModes { get; } = Enum.GetValues<ImageScaleMode>();
    public IReadOnlyList<LayoutMode> LayoutModes { get; } = Enum.GetValues<LayoutMode>();

    public ImageItem? SelectedImage
    {
        get => _selectedImage;
        set
        {
            if (_selectedImage is not null) _selectedImage.IsSelected = false;
            if (SetProperty(ref _selectedImage, value))
            {
                if (_selectedImage is not null) _selectedImage.IsSelected = true;
                _ = LoadInspectorBitmapAsync(_selectedImage);
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public BitmapSource? InspectorBitmap
    {
        get => _inspectorBitmap;
        private set => SetProperty(ref _inspectorBitmap, value);
    }

    public PrinterInfo? SelectedPrinter
    {
        get => _selectedPrinter;
        set
        {
            if (SetProperty(ref _selectedPrinter, value))
            {
                UpdatePaperSizesForPrinter(value);
                if (value is not null && !value.SupportsColor && Settings.ColorMode == PrintColorMode.Color)
                {
                    Settings.ColorMode = PrintColorMode.Grayscale;
                }
                _state.LastPrinterName = value?.QueueName;
                SaveState();
                RebuildPreview();
                Writer.NotifyPrinterChanged();
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public PrintPreset? SelectedPreset
    {
        get => _selectedPreset;
        set
        {
            if (SetProperty(ref _selectedPreset, value))
                RelayCommand.RaiseCanExecuteChanged();
        }
    }

    public PaperSizeOption SelectedPaperSize
    {
        get => _selectedPaperSize;
        set
        {
            if (SetProperty(ref _selectedPaperSize, value) && value is not null)
            {
                Settings.PaperSizeId = value.Id;
                OnPropertyChanged(nameof(IsCustomPaperSize));
                RebuildPreview();
            }
        }
    }

    public bool IsCustomPaperSize => string.Equals(Settings.PaperSizeId, "Custom", StringComparison.OrdinalIgnoreCase);

    public IReadOnlyList<PageLayoutModel> PreviewPages
    {
        get => _previewPages;
        private set
        {
            if (SetProperty(ref _previewPages, value))
            {
                OnPropertyChanged(nameof(TotalPageCount));
                OnPropertyChanged(nameof(PageIndicatorText));
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public PageLayoutModel? CurrentPageLayout
    {
        get => _currentPageLayout;
        private set => SetProperty(ref _currentPageLayout, value);
    }

    public int CurrentPageIndex
    {
        get => _currentPageIndex;
        set
        {
            var clamped = PreviewPages.Count == 0 ? 0 : Math.Clamp(value, 0, PreviewPages.Count - 1);
            if (SetProperty(ref _currentPageIndex, clamped))
            {
                CurrentPageLayout = PreviewPages.Count > 0 ? PreviewPages[clamped] : null;
                OnPropertyChanged(nameof(PageIndicatorText));
                RelayCommand.RaiseCanExecuteChanged();
            }
        }
    }

    public int TotalPageCount => PreviewPages.Count;
    public string PageIndicatorText => PreviewPages.Count == 0
        ? "0 / 0"
        : $"{CurrentPageIndex + 1} / {PreviewPages.Count}";

    public double InspectorZoom
    {
        get => _inspectorZoom;
        set => SetProperty(ref _inspectorZoom, Math.Clamp(value, 0.25, 4.0));
    }

    public bool FitInspectorToView
    {
        get => _fitInspectorToView;
        set => SetProperty(ref _fitInspectorToView, value);
    }

    public WorkspaceViewMode ViewMode
    {
        get => _viewMode;
        set
        {
            if (SetProperty(ref _viewMode, value))
            {
                OnPropertyChanged(nameof(IsPreviewMode));
                OnPropertyChanged(nameof(IsInspectorMode));
                if (value == WorkspaceViewMode.ImageInspector)
                    _ = LoadInspectorBitmapAsync(SelectedImage);
            }
        }
    }

    public bool IsPreviewMode => ViewMode == WorkspaceViewMode.PrintPreview;
    public bool IsInspectorMode => ViewMode == WorkspaceViewMode.ImageInspector;

    public AppWorkspaceMode WorkspaceMode
    {
        get => _workspaceMode;
        set
        {
            if (SetProperty(ref _workspaceMode, value))
            {
                OnPropertyChanged(nameof(IsPrintStudioMode));
                OnPropertyChanged(nameof(IsWriterMode));
                Writer.NotifyPrinterChanged();
            }
        }
    }

    public bool IsPrintStudioMode => WorkspaceMode == AppWorkspaceMode.PrintStudio;
    public bool IsWriterMode => WorkspaceMode == AppWorkspaceMode.ApexWriter;

    public bool IsDarkTheme => _themeService.CurrentTheme == AppThemeMode.Dark;
    public string ThemeButtonLabel => IsDarkTheme ? "Light theme" : "Dark theme";

    public bool IsLoadingPrinters
    {
        get => _isLoadingPrinters;
        private set => SetProperty(ref _isLoadingPrinters, value);
    }

    public bool IsImporting
    {
        get => _isImporting;
        private set => SetProperty(ref _isImporting, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public string ImageCountLabel => Images.Count == 1 ? "1 image loaded" : $"{Images.Count} images loaded";

    public bool HasImages => Images.Count > 0;

    public async Task ImportPathsAsync(IEnumerable<string> paths)
    {
        var files = ImageLoaderService.CollectSupportedFiles(paths, recurseFolders: true);
        if (files.Count == 0)
        {
            StatusMessage = "No supported image files found (JPG, PNG, BMP, TIFF, WEBP).";
            return;
        }

        IsImporting = true;
        _loadCts?.Cancel();
        _loadCts = new CancellationTokenSource();
        var token = _loadCts.Token;

        int added = 0;
        var existingPaths = new HashSet<string>(Images.Select(i => i.FilePath), StringComparer.OrdinalIgnoreCase);

        foreach (var file in files)
        {
            if (existingPaths.Contains(file)) continue;
            var item = new ImageItem(file);
            Images.Add(item);
            SelectedImage ??= item;
            added++;

            _ = Task.Run(async () =>
            {
                try
                {
                    await _imageLoader.PopulateMetadataAndThumbnailAsync(item, cancellationToken: token);
                    Application.Current.Dispatcher.Invoke(() =>
                    {
                        item.NotifyMetadataChanged();
                        RebuildPreview();
                        if (ReferenceEquals(item, SelectedImage) && ViewMode == WorkspaceViewMode.ImageInspector)
                        {
                            _ = LoadInspectorBitmapAsync(item);
                        }
                    });
                }
                catch (OperationCanceledException)
                {
                }
            }, token);
        }

        IsImporting = false;
        StatusMessage = added > 0
            ? $"Imported {added} image{(added == 1 ? "" : "s")}."
            : "Selected images are already in the queue.";
        RebuildPreview();
    }

    public void MoveImage(int oldIndex, int newIndex)
    {
        if (oldIndex < 0 || oldIndex >= Images.Count || newIndex < 0 || newIndex >= Images.Count || oldIndex == newIndex)
            return;

        Images.Move(oldIndex, newIndex);
        RebuildPreview();
    }

    public async Task RefreshPrintersAsync()
    {
        IsLoadingPrinters = true;
        StatusMessage = "Enumerating Windows printers…";
        try
        {
            var found = await _printerDiscovery.DiscoverPrintersAsync();
            Printers.Clear();
            foreach (var p in found)
                Printers.Add(p);

            if (Printers.Count == 0)
            {
                SelectedPrinter = null;
                StatusMessage = "No installed Windows printers detected.";
                return;
            }

            SelectedPrinter =
                Printers.FirstOrDefault(p => string.Equals(p.QueueName, _state.LastPrinterName, StringComparison.OrdinalIgnoreCase))
                ?? Printers.FirstOrDefault(p => p.IsDefault)
                ?? Printers[0];

            StatusMessage = $"Detected {Printers.Count} printer{(Printers.Count == 1 ? "" : "s")}.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Printer enumeration error: {ex.Message}";
        }
        finally
        {
            IsLoadingPrinters = false;
        }
    }

    public void RebuildPreview()
    {
        var pages = PrintLayoutEngine.BuildPages(Images, Settings, AvailablePaperSizes);
        PreviewPages = pages;

        if (pages.Count == 0)
        {
            CurrentPageIndex = 0;
            CurrentPageLayout = null;
        }
        else
        {
            var safeIndex = Math.Clamp(_currentPageIndex, 0, pages.Count - 1);
            _currentPageIndex = safeIndex;
            CurrentPageLayout = pages[safeIndex];
            OnPropertyChanged(nameof(CurrentPageIndex));
            OnPropertyChanged(nameof(PageIndicatorText));
        }
    }

    public void SaveState()
    {
        _state.LastSettings = Settings.Clone();
        _state.Theme = _themeService.CurrentTheme;
        _state.Presets = Presets.ToList();
        _settingsService.Save(_state);
    }

    private async Task ImportImagesDialogAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Import Images",
            Multiselect = true,
            Filter = "Supported Images|*.jpg;*.jpeg;*.png;*.bmp;*.tif;*.tiff;*.webp|All Files|*.*"
        };

        if (dialog.ShowDialog() == true)
        {
            await ImportPathsAsync(dialog.FileNames);
        }
    }

    private async Task ImportFolderDialogAsync()
    {
        var dialog = new OpenFolderDialog
        {
            Title = "Select Folder Containing Images"
        };

        if (dialog.ShowDialog() == true)
        {
            await ImportPathsAsync([dialog.FolderName]);
        }
    }

    private void RemoveImage(object? parameter)
    {
        var target = parameter as ImageItem ?? SelectedImage;
        if (target is null) return;

        int index = Images.IndexOf(target);
        if (index < 0) return;

        Images.RemoveAt(index);
        target.Dispose();

        if (ReferenceEquals(SelectedImage, target))
        {
            SelectedImage = Images.Count == 0
                ? null
                : Images[Math.Min(index, Images.Count - 1)];
        }

        StatusMessage = $"Removed {target.FileName}.";
        RebuildPreview();
    }

    private void ClearAllImages()
    {
        var result = MessageBox.Show(
            $"Remove all {Images.Count} images from the print queue?",
            "Clear Queue",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (result != MessageBoxResult.Yes) return;

        foreach (var img in Images) img.Dispose();
        Images.Clear();
        SelectedImage = null;
        InspectorBitmap = null;
        StatusMessage = "Queue cleared.";
        RebuildPreview();
    }

    private void RotateSelected(int deltaDegrees)
    {
        if (SelectedImage is null) return;
        SelectedImage.RotationDegrees += deltaDegrees;
        _ = LoadInspectorBitmapAsync(SelectedImage);
        RebuildPreview();
    }

    private void AutoOrientAllImages()
    {
        bool targetLandscape = Settings.Orientation == PrintOrientationMode.Landscape;
        if (Settings.Orientation == PrintOrientationMode.AutoDetect)
        {
            RebuildPreview();
            StatusMessage = "Auto-orientation applied to preview layout.";
            return;
        }

        int rotated = 0;
        foreach (var item in Images)
        {
            if (item.IsLandscape != targetLandscape)
            {
                item.RotationDegrees += 90;
                rotated++;
            }
        }

        if (SelectedImage is not null) _ = LoadInspectorBitmapAsync(SelectedImage);
        RebuildPreview();
        StatusMessage = rotated > 0
            ? $"Rotated {rotated} image{(rotated == 1 ? "" : "s")} to match page orientation."
            : "All images already match the page orientation.";
    }

    private async Task LoadInspectorBitmapAsync(ImageItem? item)
    {
        if (item is null)
        {
            InspectorBitmap = null;
            return;
        }

        try
        {
            var rotation = item.RotationDegrees;
            var grayscale = Settings.ColorMode == PrintColorMode.Grayscale;
            var path = item.FilePath;

            var bmp = await Task.Run(() =>
            {
                using var sk = _imageLoader.DecodeOrientedBitmap(path, maxDimensionPx: 1800);
                return ImageRenderHelper.RenderProcessedBitmap(sk, rotation, grayscale, 1800);
            });

            if (ReferenceEquals(item, SelectedImage))
                InspectorBitmap = bmp;
        }
        catch
        {
            if (ReferenceEquals(item, SelectedImage))
                InspectorBitmap = item.Thumbnail;
        }
    }

    private void UpdatePaperSizesForPrinter(PrinterInfo? printer)
    {
        var previousId = Settings.PaperSizeId;
        AvailablePaperSizes.Clear();
        var list = printer?.SupportedPaperSizes ?? PaperSizeOption.StandardSizes;
        foreach (var size in list)
            AvailablePaperSizes.Add(size);

        SelectedPaperSize = AvailablePaperSizes.FirstOrDefault(s =>
            string.Equals(s.Id, previousId, StringComparison.OrdinalIgnoreCase))
            ?? AvailablePaperSizes[0];
    }

    private void ToggleTheme()
    {
        var next = IsDarkTheme ? AppThemeMode.Light : AppThemeMode.Dark;
        _themeService.ApplyTheme(next);
        OnPropertyChanged(nameof(IsDarkTheme));
        OnPropertyChanged(nameof(ThemeButtonLabel));
        SaveState();
    }

    private void SaveCurrentPreset()
    {
        var dialog = new SavePresetWindow(IsDarkTheme)
        {
            Owner = Application.Current.MainWindow
        };

        if (dialog.ShowDialog() != true || string.IsNullOrWhiteSpace(dialog.PresetName))
            return;

        var preset = new PrintPreset
        {
            Name = dialog.PresetName.Trim(),
            Settings = Settings.Clone()
        };

        Presets.Add(preset);
        SelectedPreset = preset;
        SaveState();
        StatusMessage = $"Saved preset '{preset.Name}'.";
    }

    private void LoadSelectedPreset()
    {
        if (SelectedPreset is null) return;
        Settings.CopyFrom(SelectedPreset.Settings);

        SelectedPaperSize = AvailablePaperSizes.FirstOrDefault(s =>
            string.Equals(s.Id, Settings.PaperSizeId, StringComparison.OrdinalIgnoreCase))
            ?? AvailablePaperSizes[0];

        RebuildPreview();
        StatusMessage = $"Applied preset '{SelectedPreset.Name}'.";
    }

    private void DeleteSelectedPreset()
    {
        if (SelectedPreset is null) return;
        var name = SelectedPreset.Name;
        Presets.Remove(SelectedPreset);
        SelectedPreset = Presets.FirstOrDefault();
        SaveState();
        StatusMessage = $"Deleted preset '{name}'.";
    }

    private async Task ExecutePrintAsync()
    {
        if (SelectedPrinter is null)
        {
            StatusMessage = "Select an available printer before printing.";
            return;
        }

        if (Images.Count == 0)
        {
            StatusMessage = "Import at least one image before printing.";
            return;
        }

        using var cts = new CancellationTokenSource();
        var progressVm = new PrintProgressViewModel(cts)
        {
            TotalPages = Math.Max(1, PreviewPages.Count),
            StatusMessage = $"Preparing job for {SelectedPrinter.QueueName}…"
        };

        var progressWindow = new PrintProgressWindow(progressVm, IsDarkTheme)
        {
            Owner = Application.Current.MainWindow
        };

        var progress = new Progress<(int CurrentPage, int TotalPages, string Status)>(update =>
        {
            progressVm.TotalPages = Math.Max(1, update.TotalPages);
            progressVm.CurrentPage = update.CurrentPage;
            progressVm.StatusMessage = update.Status;
        });

        progressWindow.Show();

        var result = await _printExecution.SubmitPrintJobAsync(
            SelectedPrinter,
            Images.ToList(),
            Settings.Clone(),
            progress,
            cts.Token);

        progressVm.IsCompleted = true;
        progressVm.HasError = !result.Succeeded;
        progressVm.CurrentPage = result.Succeeded ? progressVm.TotalPages : progressVm.CurrentPage;
        progressVm.StatusMessage = result.Message;
        StatusMessage = result.Message;

        if (!result.Succeeded)
        {
            MessageBox.Show(
                result.Message,
                "Print Failed",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
        }
    }

    private void OnSettingsPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(PrintSettings.PaperSizeId))
            OnPropertyChanged(nameof(IsCustomPaperSize));

        if (e.PropertyName is nameof(PrintSettings.ColorMode) && ViewMode == WorkspaceViewMode.ImageInspector)
            _ = LoadInspectorBitmapAsync(SelectedImage);

        RebuildPreview();
        SaveState();
    }

    private void OnImagesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(ImageCountLabel));
        OnPropertyChanged(nameof(HasImages));
        RelayCommand.RaiseCanExecuteChanged();
    }

    public void Dispose()
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        SaveState();
        foreach (var item in Images) item.Dispose();
    }
}

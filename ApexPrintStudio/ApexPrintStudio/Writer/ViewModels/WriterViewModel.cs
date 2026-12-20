using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ApexPrintStudio.Helpers;
using ApexPrintStudio.Models;
using ApexPrintStudio.Views;
using ApexPrintStudio.Writer.Services;
using ApexPrintStudio.Writer.Views;
using Microsoft.Win32;

namespace ApexPrintStudio.Writer.ViewModels;

public sealed class WriterViewModel : ObservableObject
{
    private readonly WriterDocumentService _documentService = new();
    private readonly PdfExportService _pdfExportService = new();
    private readonly WriterPrintService _printService = new();
    private readonly Func<PrinterInfo?> _getActivePrinter;
    private readonly Func<bool> _getIsDarkTheme;
    private readonly Action<string> _reportStatus;

    private WriterDocumentTab? _activeTab;
    private WriterRibbonTab _activeRibbonTab = WriterRibbonTab.Home;
    private bool _showMarginGuides = true;
    private bool _showHeaderFooterPreview = true;
    private bool _openPdfAfterExport = true;
    private WriterCanvasMode _canvasMode = WriterCanvasMode.SplitView;
    private bool _isFindBarOpen;
    private string _findText = string.Empty;
    private string _replaceText = string.Empty;
    private bool _findMatchCase;
    private int _newDocCounter = 1;

    private string _selectedHeadingStyle = "Normal";
    private string _selectedFontFamily = "Segoe UI";
    private double _selectedFontSizePt = 11;
    private double _selectedLineSpacing = 1.25;
    private double _selectedParagraphSpacingPt = 8;

    public WriterViewModel(
        Func<PrinterInfo?> getActivePrinter,
        Func<bool> getIsDarkTheme,
        Action<string> reportStatus)
    {
        _getActivePrinter = getActivePrinter;
        _getIsDarkTheme = getIsDarkTheme;
        _reportStatus = reportStatus;

        OpenTabs = [];
        AvailableFonts = Fonts.SystemFontFamilies
            .Select(f => f.Source)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase)
            .ToList();

        HeadingStyles = ["Normal", "Heading 1", "Heading 2", "Heading 3"];
        FontSizes = [8, 9, 10, 10.5, 11, 12, 14, 16, 18, 20, 24, 28, 32, 36, 48, 72];
        LineSpacings = [1.0, 1.15, 1.25, 1.5, 1.75, 2.0, 2.5];
        PaperSizes = Enum.GetValues<WriterPaperSize>();
        Orientations = Enum.GetValues<WriterOrientation>();
        CanvasModes = Enum.GetValues<WriterCanvasMode>();

        SwitchRibbonCommand = new RelayCommand(p =>
        {
            if (p is WriterRibbonTab rt) ActiveRibbonTab = rt;
            else if (p is string s && Enum.TryParse<WriterRibbonTab>(s, out var parsed)) ActiveRibbonTab = parsed;
        });

        SwitchCanvasModeCommand = new RelayCommand(p =>
        {
            if (p is WriterCanvasMode cm) CanvasMode = cm;
            else if (p is string s && Enum.TryParse<WriterCanvasMode>(s, out var parsed)) CanvasMode = parsed;
        });

        NewDocumentCommand = new RelayCommand(CreateNewDocument);
        OpenDocumentCommand = new RelayCommand(OpenDocumentDialog);
        SaveDocumentCommand = new RelayCommand(() => SaveActiveDocument(saveAs: false), () => ActiveTab is not null);
        SaveAsDocumentCommand = new RelayCommand(() => SaveActiveDocument(saveAs: true), () => ActiveTab is not null);
        CloseTabCommand = new RelayCommand(CloseTab, p => p is WriterDocumentTab || ActiveTab is not null);

        ExportPdfCommand = new AsyncRelayCommand(ExportPdfAsync, () => ActiveTab is not null);
        ExportDocxCommand = new RelayCommand(ExportDocxDialog, () => ActiveTab is not null);
        PrintDocumentCommand = new AsyncRelayCommand(PrintActiveDocumentAsync, () => ActiveTab is not null);
        EditMetadataCommand = new RelayCommand(OpenMetadataDialog, () => ActiveTab is not null);

        ZoomInCommand = new RelayCommand(() => { if (ActiveTab is not null) ActiveTab.ZoomLevel += 0.15; });
        ZoomOutCommand = new RelayCommand(() => { if (ActiveTab is not null) ActiveTab.ZoomLevel -= 0.15; });
        ZoomResetCommand = new RelayCommand(() => { if (ActiveTab is not null) ActiveTab.ZoomLevel = 1.0; });
        ToggleFindBarCommand = new RelayCommand(() => IsFindBarOpen = !IsFindBarOpen);
        CloseFindBarCommand = new RelayCommand(() => IsFindBarOpen = false);

        // Create initial blank tab cleanly.
        CreateNewDocument();
    }

    public ObservableCollection<WriterDocumentTab> OpenTabs { get; }
    public IReadOnlyList<string> HeadingStyles { get; }
    public IReadOnlyList<string> AvailableFonts { get; }
    public IReadOnlyList<double> FontSizes { get; }
    public IReadOnlyList<double> LineSpacings { get; }
    public IReadOnlyList<WriterPaperSize> PaperSizes { get; }
    public IReadOnlyList<WriterOrientation> Orientations { get; }
    public IReadOnlyList<WriterCanvasMode> CanvasModes { get; }

    public ICommand SwitchRibbonCommand { get; }
    public ICommand SwitchCanvasModeCommand { get; }
    public ICommand NewDocumentCommand { get; }
    public ICommand OpenDocumentCommand { get; }
    public ICommand SaveDocumentCommand { get; }
    public ICommand SaveAsDocumentCommand { get; }
    public ICommand CloseTabCommand { get; }
    public ICommand ExportPdfCommand { get; }
    public ICommand ExportDocxCommand { get; }
    public ICommand PrintDocumentCommand { get; }
    public ICommand EditMetadataCommand { get; }
    public ICommand ZoomInCommand { get; }
    public ICommand ZoomOutCommand { get; }
    public ICommand ZoomResetCommand { get; }
    public ICommand ToggleFindBarCommand { get; }
    public ICommand CloseFindBarCommand { get; }

    public WriterDocumentTab? ActiveTab
    {
        get => _activeTab;
        set
        {
            if (SetProperty(ref _activeTab, value))
            {
                OnPropertyChanged(nameof(HasActiveTab));
                OnPropertyChanged(nameof(StatusLine));
                RelayCommand.RaiseCanExecuteChanged();
                if (value is not null)
                {
                    SelectedLineSpacing = value.Layout.DefaultLineSpacing;
                    SelectedParagraphSpacingPt = value.Layout.DefaultParagraphSpacingPt;
                }
            }
        }
    }

    public bool HasActiveTab => ActiveTab is not null;

    public WriterRibbonTab ActiveRibbonTab
    {
        get => _activeRibbonTab;
        set
        {
            if (SetProperty(ref _activeRibbonTab, value))
            {
                OnPropertyChanged(nameof(IsHomeRibbon));
                OnPropertyChanged(nameof(IsInsertRibbon));
                OnPropertyChanged(nameof(IsLayoutRibbon));
                OnPropertyChanged(nameof(IsViewRibbon));
                OnPropertyChanged(nameof(IsExportRibbon));
            }
        }
    }

    public bool IsHomeRibbon => ActiveRibbonTab == WriterRibbonTab.Home;
    public bool IsInsertRibbon => ActiveRibbonTab == WriterRibbonTab.Insert;
    public bool IsLayoutRibbon => ActiveRibbonTab == WriterRibbonTab.Layout;
    public bool IsViewRibbon => ActiveRibbonTab == WriterRibbonTab.View;
    public bool IsExportRibbon => ActiveRibbonTab == WriterRibbonTab.Export;

    public bool ShowMarginGuides
    {
        get => _showMarginGuides;
        set => SetProperty(ref _showMarginGuides, value);
    }

    public bool ShowHeaderFooterPreview
    {
        get => _showHeaderFooterPreview;
        set => SetProperty(ref _showHeaderFooterPreview, value);
    }

    public bool OpenPdfAfterExport
    {
        get => _openPdfAfterExport;
        set => SetProperty(ref _openPdfAfterExport, value);
    }

    public WriterCanvasMode CanvasMode
    {
        get => _canvasMode;
        set
        {
            if (SetProperty(ref _canvasMode, value))
            {
                OnPropertyChanged(nameof(IsPageEditorVisible));
                OnPropertyChanged(nameof(IsPrintLayoutVisible));
                OnPropertyChanged(nameof(IsSplitView));
                OnPropertyChanged(nameof(CanvasModeLabel));
                OnPropertyChanged(nameof(StatusLine));
            }
        }
    }

    public bool IsPageEditorVisible => CanvasMode is WriterCanvasMode.PageEditor or WriterCanvasMode.SplitView;
    public bool IsPrintLayoutVisible => CanvasMode is WriterCanvasMode.PrintLayout or WriterCanvasMode.SplitView;
    public bool IsSplitView => CanvasMode == WriterCanvasMode.SplitView;

    public string CanvasModeLabel => CanvasMode switch
    {
        WriterCanvasMode.PageEditor => "Page Editor",
        WriterCanvasMode.PrintLayout => "Print Layout",
        _ => "Split View"
    };

    public bool IsFindBarOpen
    {
        get => _isFindBarOpen;
        set => SetProperty(ref _isFindBarOpen, value);
    }

    public string FindText
    {
        get => _findText;
        set => SetProperty(ref _findText, value);
    }

    public string ReplaceText
    {
        get => _replaceText;
        set => SetProperty(ref _replaceText, value);
    }

    public bool FindMatchCase
    {
        get => _findMatchCase;
        set => SetProperty(ref _findMatchCase, value);
    }

    public string SelectedHeadingStyle
    {
        get => _selectedHeadingStyle;
        set => SetProperty(ref _selectedHeadingStyle, value);
    }

    public string SelectedFontFamily
    {
        get => _selectedFontFamily;
        set => SetProperty(ref _selectedFontFamily, value);
    }

    public double SelectedFontSizePt
    {
        get => _selectedFontSizePt;
        set => SetProperty(ref _selectedFontSizePt, value);
    }

    public double SelectedLineSpacing
    {
        get => _selectedLineSpacing;
        set
        {
            if (SetProperty(ref _selectedLineSpacing, value) && ActiveTab is not null)
                ActiveTab.Layout.DefaultLineSpacing = value;
        }
    }

    public double SelectedParagraphSpacingPt
    {
        get => _selectedParagraphSpacingPt;
        set
        {
            if (SetProperty(ref _selectedParagraphSpacingPt, value) && ActiveTab is not null)
                ActiveTab.Layout.DefaultParagraphSpacingPt = value;
        }
    }

    public string ActivePrinterName => _getActivePrinter()?.QueueName ?? "No printer selected";

    public string StatusLine => ActiveTab is null
        ? "Apex Writer — Ready"
        : $"Words: {ActiveTab.WordCount}  ·  Characters: {ActiveTab.CharacterCount}  ·  Pages: {ActiveTab.EstimatedPageCount}  ·  {CanvasModeLabel}  ·  {ActiveTab.Layout.PageSizeSummary}";

    public void NotifyActiveDocumentChanged()
    {
        if (ActiveTab is null) return;
        ActiveTab.IsDirty = true;
        ActiveTab.RefreshCounts();
        OnPropertyChanged(nameof(StatusLine));
    }

    public void UpdateComputedPageCount(int actualPages)
    {
        if (ActiveTab is null) return;
        int clamped = Math.Max(1, actualPages);
        if (ActiveTab.EstimatedPageCount != clamped)
        {
            ActiveTab.EstimatedPageCount = clamped;
            OnPropertyChanged(nameof(StatusLine));
        }
    }

    public void NotifyPrinterChanged() => OnPropertyChanged(nameof(ActivePrinterName));

    private void CreateNewDocument()
    {
        var name = $"Document {_newDocCounter++}";
        var tab = _documentService.CreateBlankDocument(name);
        OpenTabs.Add(tab);
        ActiveTab = tab;
        _reportStatus($"Created {name}.");
    }

    private void OpenDocumentDialog()
    {
        var dialog = new OpenFileDialog
        {
            Title = "Open Document — Apex Writer",
            Filter = "All Supported Documents|*.apxdoc;*.docx;*.rtf;*.txt|Apex Writer Document (*.apxdoc)|*.apxdoc|Word Document (*.docx)|*.docx|Rich Text (*.rtf)|*.rtf|Plain Text (*.txt)|*.txt|All Files|*.*"
        };

        if (dialog.ShowDialog() != true) return;

        try
        {
            var existing = OpenTabs.FirstOrDefault(t =>
                string.Equals(t.FilePath, dialog.FileName, StringComparison.OrdinalIgnoreCase));
            if (existing is not null)
            {
                ActiveTab = existing;
                _reportStatus($"Switched to {existing.DisplayName}.");
                return;
            }

            var tab = _documentService.OpenDocument(dialog.FileName);
            OpenTabs.Add(tab);
            ActiveTab = tab;
            _reportStatus($"Opened {Path.GetFileName(dialog.FileName)}.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                ex.Message,
                "Could Not Open Document",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            _reportStatus($"Failed to open document: {ex.Message}");
        }
    }

    private bool SaveActiveDocument(bool saveAs)
    {
        var tab = ActiveTab;
        if (tab is null) return false;

        string? targetPath = tab.FilePath;
        if (saveAs || string.IsNullOrWhiteSpace(targetPath))
        {
            var dialog = new SaveFileDialog
            {
                Title = "Save Document — Apex Writer",
                FileName = tab.DisplayName,
                DefaultExt = ".apxdoc",
                Filter = "Apex Writer Document (*.apxdoc)|*.apxdoc|Word Document (*.docx)|*.docx|Rich Text (*.rtf)|*.rtf|Plain Text (*.txt)|*.txt"
            };

            if (dialog.ShowDialog() != true) return false;
            targetPath = dialog.FileName;
        }

        try
        {
            _documentService.SaveDocument(tab, targetPath);
            OnPropertyChanged(nameof(StatusLine));
            _reportStatus($"Saved {Path.GetFileName(targetPath)}.");
            return true;
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                ex.Message,
                "Save Failed",
                MessageBoxButton.OK,
                MessageBoxImage.Warning);
            _reportStatus($"Save failed: {ex.Message}");
            return false;
        }
    }

    private void CloseTab(object? parameter)
    {
        var target = parameter as WriterDocumentTab ?? ActiveTab;
        if (target is null) return;

        if (target.IsDirty)
        {
            var choice = MessageBox.Show(
                $"Save changes to '{target.DisplayName}' before closing?",
                "Apex Writer",
                MessageBoxButton.YesNoCancel,
                MessageBoxImage.Question);

            if (choice == MessageBoxResult.Cancel) return;
            if (choice == MessageBoxResult.Yes)
            {
                ActiveTab = target;
                if (!SaveActiveDocument(saveAs: false)) return;
            }
        }

        int idx = OpenTabs.IndexOf(target);
        OpenTabs.Remove(target);

        if (OpenTabs.Count == 0)
        {
            CreateNewDocument();
        }
        else if (ReferenceEquals(ActiveTab, target))
        {
            ActiveTab = OpenTabs[Math.Min(idx, OpenTabs.Count - 1)];
        }
    }

    private void ExportDocxDialog()
    {
        var tab = ActiveTab;
        if (tab is null) return;

        var dialog = new SaveFileDialog
        {
            Title = "Export Word Document (.docx)",
            FileName = tab.DisplayName,
            DefaultExt = ".docx",
            Filter = "Word Document (*.docx)|*.docx"
        };

        if (dialog.ShowDialog() != true) return;

        try
        {
            var docx = new DocxService();
            docx.ExportDocx(tab, dialog.FileName);
            _reportStatus($"Exported DOCX: {Path.GetFileName(dialog.FileName)}.");
        }
        catch (Exception ex)
        {
            MessageBox.Show(ex.Message, "DOCX Export Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
            _reportStatus($"DOCX export failed: {ex.Message}");
        }
    }

    private async Task ExportPdfAsync()
    {
        var tab = ActiveTab;
        if (tab is null) return;

        var dialog = new SaveFileDialog
        {
            Title = "Export PDF — Apex Writer",
            FileName = tab.DisplayName,
            DefaultExt = ".pdf",
            Filter = "PDF Document (*.pdf)|*.pdf"
        };

        if (dialog.ShowDialog() != true) return;

        using var cts = new CancellationTokenSource();
        var progressWindow = new PdfExportProgressWindow(cts, _getIsDarkTheme())
        {
            Owner = Application.Current.MainWindow
        };
        progressWindow.Show();

        var progress = new Progress<(int CurrentPage, int TotalPages, string Status)>(u =>
        {
            progressWindow.UpdateProgress(u.CurrentPage, u.TotalPages, u.Status);
        });

        var result = await _pdfExportService.ExportToPdfAsync(tab, dialog.FileName, progress, cts.Token);
        progressWindow.SetCompleted(result.Succeeded, result.Message, result.OutputPath);
        _reportStatus(result.Message);

        if (result.Succeeded && OpenPdfAfterExport && !string.IsNullOrWhiteSpace(result.OutputPath))
        {
            try
            {
                PdfExportService.OpenInDefaultViewer(result.OutputPath);
            }
            catch (Exception ex)
            {
                _reportStatus($"PDF saved, but viewer could not launch: {ex.Message}");
            }
        }
        else if (!result.Succeeded)
        {
            MessageBox.Show(result.Message, "PDF Export Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private async Task PrintActiveDocumentAsync()
    {
        var tab = ActiveTab;
        var printer = _getActivePrinter();
        if (tab is null) return;

        if (printer is null)
        {
            MessageBox.Show(
                "No Windows printer is currently selected. Switch to Image Print Studio to refresh or pick a printer.",
                "No Printer Selected",
                MessageBoxButton.OK,
                MessageBoxImage.Information);
            return;
        }

        _reportStatus($"Sending '{tab.DisplayName}' to {printer.QueueName}…");
        var result = await _printService.PrintDocumentAsync(printer, tab, CancellationToken.None);
        _reportStatus(result.Message);

        if (!result.Succeeded)
        {
            MessageBox.Show(result.Message, "Document Print Failed", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OpenMetadataDialog()
    {
        if (ActiveTab is null) return;
        var dialog = new DocumentPropertiesWindow(ActiveTab.Metadata, _getIsDarkTheme())
        {
            Owner = Application.Current.MainWindow
        };

        if (dialog.ShowDialog() == true)
        {
            ActiveTab.DisplayName = string.IsNullOrWhiteSpace(ActiveTab.Metadata.Title)
                ? ActiveTab.DisplayName
                : ActiveTab.Metadata.Title;
            ActiveTab.IsDirty = true;
            _reportStatus("Updated document metadata.");
        }
    }
}

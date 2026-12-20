using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;
using ApexPrintStudio.Helpers;
using ApexPrintStudio.Models;
using ApexPrintStudio.Writer.ViewModels;
using Microsoft.Win32;

namespace ApexPrintStudio.Writer.Views;

public partial class WriterView : UserControl
{
    private const int MaxRenderedPreviewPages = 60;

    private readonly DispatcherTimer _paginationTimer;
    private WriterViewModel? _viewModel;
    private WriterDocumentTab? _boundTab;
    private FlowDocument? _previewDocument;
    private bool _suppressEditorChanged;
    private bool _paginationDirty;
    private TextPointer? _lastFindPointer;

    public WriterView()
    {
        InitializeComponent();

        _paginationTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(260)
        };
        _paginationTimer.Tick += (_, _) =>
        {
            _paginationTimer.Stop();
            if (_paginationDirty)
            {
                _paginationDirty = false;
                RebuildPaginatedPreview();
            }
        };

        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) =>
        {
            UpdateCanvasModeColumns();
            SchedulePaginationRebuild(immediate: true);
        };
        Unloaded += (_, _) =>
        {
            _paginationTimer.Stop();
            PaginatedPagesHost.Children.Clear();
            _previewDocument = null;
        };
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (_viewModel is not null)
            _viewModel.PropertyChanged -= OnViewModelPropertyChanged;

        _viewModel = DataContext as WriterViewModel;
        if (_viewModel is not null)
        {
            _viewModel.PropertyChanged += OnViewModelPropertyChanged;
            BindActiveTab(_viewModel.ActiveTab);
            UpdateCanvasModeColumns();
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_viewModel is null) return;

        if (e.PropertyName == nameof(WriterViewModel.ActiveTab))
        {
            BindActiveTab(_viewModel.ActiveTab);
        }
        else if (e.PropertyName == nameof(WriterViewModel.CanvasMode))
        {
            UpdateCanvasModeColumns();
            SchedulePaginationRebuild(immediate: _viewModel.IsPrintLayoutVisible);
        }
        else if (e.PropertyName == nameof(WriterViewModel.ShowMarginGuides) ||
                 e.PropertyName == nameof(WriterViewModel.ShowHeaderFooterPreview))
        {
            SchedulePaginationRebuild(immediate: true);
        }
    }

    private void UpdateCanvasModeColumns()
    {
        if (_viewModel is null) return;

        switch (_viewModel.CanvasMode)
        {
            case WriterCanvasMode.PageEditor:
                EditorColumn.Width = new GridLength(1, GridUnitType.Star);
                SplitterColumn.Width = new GridLength(0);
                PreviewColumn.Width = new GridLength(0);
                break;

            case WriterCanvasMode.PrintLayout:
                EditorColumn.Width = new GridLength(0);
                SplitterColumn.Width = new GridLength(0);
                PreviewColumn.Width = new GridLength(1, GridUnitType.Star);
                break;

            default:
                EditorColumn.Width = new GridLength(1, GridUnitType.Star);
                SplitterColumn.Width = new GridLength(6);
                PreviewColumn.Width = new GridLength(1, GridUnitType.Star);
                break;
        }
    }

    private void BindActiveTab(WriterDocumentTab? tab)
    {
        if (_boundTab is not null)
            _boundTab.Layout.PropertyChanged -= OnActiveLayoutChanged;

        _boundTab = tab;
        _lastFindPointer = null;
        if (tab is null) return;

        _suppressEditorChanged = true;
        try
        {
            EditorBox.Document = tab.Document;
            ApplyPageGeometry(tab);
        }
        finally
        {
            _suppressEditorChanged = false;
        }

        tab.Layout.PropertyChanged += OnActiveLayoutChanged;
        SchedulePaginationRebuild(immediate: true);
    }

    private void OnActiveLayoutChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_boundTab is null) return;
        ApplyPageGeometry(_boundTab);
        SchedulePaginationRebuild(immediate: false);
    }

    private void ApplyPageGeometry(WriterDocumentTab tab)
    {
        double wDip = UnitConverter.MmToDip(tab.Layout.PageWidthMm);
        double hDip = UnitConverter.MmToDip(tab.Layout.PageHeightMm);

        PagePaperBorder.Width = wDip;
        PagePaperBorder.MinHeight = hDip;

        double top = UnitConverter.MmToDip(tab.Layout.MarginTopMm);
        double bottom = UnitConverter.MmToDip(tab.Layout.MarginBottomMm);
        double left = UnitConverter.MmToDip(tab.Layout.MarginLeftMm);
        double right = UnitConverter.MmToDip(tab.Layout.MarginRightMm);

        MarginGuideRect.Margin = new Thickness(left, top, right, bottom);
        EditorBox.Padding = new Thickness(left, top, right, bottom);
        tab.Layout.ApplyToFlowDocument(tab.Document);

        HeaderPreviewText.Margin = new Thickness(left, Math.Max(6, (top - 16) * 0.45), right, 0);
        FooterPreviewText.Margin = new Thickness(left, 0, right, Math.Max(6, (bottom - 16) * 0.45));
        FooterPreviewText.Text = FormatFooterLabel(tab.Layout, 1, tab.EstimatedPageCount);

        DrawEditorPageBreakGuides(tab, wDip, hDip, top, bottom, left, right, tab.EstimatedPageCount);
    }

    private void DrawEditorPageBreakGuides(
        WriterDocumentTab tab,
        double pageWDip,
        double pageHDip,
        double topDip,
        double bottomDip,
        double leftDip,
        double rightDip,
        int pageCount)
    {
        PageBreakOverlayCanvas.Children.Clear();
        double usableH = Math.Max(120, pageHDip - topDip - bottomDip);
        double contentH = Math.Max(pageHDip, topDip + bottomDip + Math.Max(1, pageCount) * usableH);
        PagePaperBorder.MinHeight = Math.Max(pageHDip, contentH);

        if (pageCount <= 1) return;

        int maxGuides = Math.Min(pageCount - 1, MaxRenderedPreviewPages);
        var lineBrush = new SolidColorBrush(Color.FromArgb(180, 100, 116, 139));
        var badgeBg = new SolidColorBrush(Color.FromArgb(230, 241, 245, 249));
        var badgeBorder = new SolidColorBrush(Color.FromRgb(203, 213, 225));
        var badgeFg = new SolidColorBrush(Color.FromRgb(71, 85, 105));

        for (int i = 1; i <= maxGuides; i++)
        {
            double y = topDip + i * usableH;

            var breakLine = new Line
            {
                X1 = 0,
                X2 = pageWDip,
                Y1 = y,
                Y2 = y,
                Stroke = lineBrush,
                StrokeThickness = 1,
                StrokeDashArray = new DoubleCollection { 6, 4 }
            };
            PageBreakOverlayCanvas.Children.Add(breakLine);

            var badge = new Border
            {
                Background = badgeBg,
                BorderBrush = badgeBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(6, 1, 6, 1),
                Child = new TextBlock
                {
                    Text = $"Page {i}  →  Page {i + 1}",
                    FontSize = 9.5,
                    FontWeight = FontWeights.SemiBold,
                    Foreground = badgeFg
                }
            };
            Canvas.SetLeft(badge, Math.Max(8, leftDip));
            Canvas.SetTop(badge, Math.Max(0, y - 9));
            PageBreakOverlayCanvas.Children.Add(badge);
        }
    }

    private void SchedulePaginationRebuild(bool immediate)
    {
        _paginationDirty = true;
        _paginationTimer.Stop();

        if (immediate && IsLoaded)
        {
            _paginationDirty = false;
            RebuildPaginatedPreview();
        }
        else
        {
            _paginationTimer.Start();
        }
    }

    private void RebuildPaginatedPreview()
    {
        if (_boundTab is null || _viewModel is null) return;

        var tab = _boundTab;
        double pageWDip = UnitConverter.MmToDip(tab.Layout.PageWidthMm);
        double pageHDip = UnitConverter.MmToDip(tab.Layout.PageHeightMm);
        double topDip = UnitConverter.MmToDip(tab.Layout.MarginTopMm);
        double bottomDip = UnitConverter.MmToDip(tab.Layout.MarginBottomMm);
        double leftDip = UnitConverter.MmToDip(tab.Layout.MarginLeftMm);
        double rightDip = UnitConverter.MmToDip(tab.Layout.MarginRightMm);

        FlowDocument? cloned = CloneFlowDocumentForPagination(tab.Document);
        if (cloned is null) return;

        cloned.PageWidth = pageWDip;
        cloned.PageHeight = pageHDip;
        cloned.PagePadding = new Thickness(leftDip, topDip, rightDip, bottomDip);
        cloned.ColumnWidth = double.PositiveInfinity;
        cloned.Background = Brushes.White;
        cloned.Foreground = new SolidColorBrush(Color.FromRgb(17, 24, 39));

        var paginator = ((IDocumentPaginatorSource)cloned).DocumentPaginator;
        paginator.PageSize = new Size(pageWDip, pageHDip);
        paginator.ComputePageCount();

        int totalPages = Math.Max(1, paginator.PageCount);
        _previewDocument = cloned;
        _viewModel.UpdateComputedPageCount(totalPages);

        PaginationBadgeText.Text = totalPages == 1 ? "1 page" : $"{totalPages} pages";
        FooterPreviewText.Text = FormatFooterLabel(tab.Layout, 1, totalPages);
        DrawEditorPageBreakGuides(tab, pageWDip, pageHDip, topDip, bottomDip, leftDip, rightDip, totalPages);

        // Build real stacked DocumentPageView sheets only when the Print Layout pane is visible.
        PaginatedPagesHost.Children.Clear();
        if (!_viewModel.IsPrintLayoutVisible) return;

        int pagesToRender = Math.Min(totalPages, MaxRenderedPreviewPages);
        var paperBorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225));
        var guideStrokeBrush = new SolidColorBrush(Color.FromArgb(115, 96, 165, 250));
        var hfBrush = new SolidColorBrush(Color.FromRgb(100, 116, 139));
        var captionBrush = new SolidColorBrush(Color.FromRgb(148, 163, 184));

        for (int i = 0; i < pagesToRender; i++)
        {
            var sheetGrid = new Grid
            {
                Width = pageWDip,
                Height = pageHDip,
                Background = Brushes.White
            };

            // Actual paginated document visual from WPF's native DocumentPaginator
            var pageView = new DocumentPageView
            {
                DocumentPaginator = paginator,
                PageNumber = i,
                Width = pageWDip,
                Height = pageHDip
            };
            sheetGrid.Children.Add(pageView);

            // Optional margin guide overlay aligned identically with PDF export margins
            if (_viewModel.ShowMarginGuides)
            {
                sheetGrid.Children.Add(new Rectangle
                {
                    Margin = new Thickness(leftDip, topDip, rightDip, bottomDip),
                    Stroke = guideStrokeBrush,
                    StrokeThickness = 1,
                    StrokeDashArray = new DoubleCollection { 4, 4 },
                    IsHitTestVisible = false
                });
            }

            // Optional header & footer bands positioned cleanly inside top/bottom margins
            if (_viewModel.ShowHeaderFooterPreview)
            {
                if (!string.IsNullOrWhiteSpace(tab.Layout.HeaderText))
                {
                    sheetGrid.Children.Add(new TextBlock
                    {
                        Text = tab.Layout.HeaderText,
                        FontSize = 9.5,
                        Foreground = hfBrush,
                        TextAlignment = TextAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Top,
                        Margin = new Thickness(leftDip, Math.Max(6, (topDip - 15) * 0.45), rightDip, 0),
                        IsHitTestVisible = false
                    });
                }

                string footerLabel = FormatFooterLabel(tab.Layout, i + 1, totalPages);
                if (!string.IsNullOrWhiteSpace(footerLabel))
                {
                    sheetGrid.Children.Add(new TextBlock
                    {
                        Text = footerLabel,
                        FontSize = 9.5,
                        Foreground = hfBrush,
                        TextAlignment = TextAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Bottom,
                        Margin = new Thickness(leftDip, 0, rightDip, Math.Max(6, (bottomDip - 15) * 0.45)),
                        IsHitTestVisible = false
                    });
                }
            }

            var paperBorder = new Border
            {
                Width = pageWDip,
                Height = pageHDip,
                Background = Brushes.White,
                BorderBrush = paperBorderBrush,
                BorderThickness = new Thickness(1),
                Effect = new DropShadowEffect
                {
                    BlurRadius = 18,
                    ShadowDepth = 4,
                    Direction = 270,
                    Opacity = 0.28,
                    Color = Colors.Black
                },
                Child = sheetGrid
            };

            var wrapper = new StackPanel
            {
                Margin = new Thickness(0, 0, 0, 22),
                HorizontalAlignment = HorizontalAlignment.Center
            };
            wrapper.Children.Add(new TextBlock
            {
                Text = $"Page {i + 1} of {totalPages}",
                FontSize = 10.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = captionBrush,
                Margin = new Thickness(2, 0, 0, 6)
            });
            wrapper.Children.Add(paperBorder);

            PaginatedPagesHost.Children.Add(wrapper);
        }

        if (totalPages > MaxRenderedPreviewPages)
        {
            PaginatedPagesHost.Children.Add(new Border
            {
                Width = Math.Min(pageWDip, 520),
                Padding = new Thickness(16, 12, 16, 12),
                Margin = new Thickness(0, 0, 0, 20),
                CornerRadius = new CornerRadius(8),
                Background = new SolidColorBrush(Color.FromArgb(40, 148, 163, 184)),
                BorderBrush = paperBorderBrush,
                BorderThickness = new Thickness(1),
                Child = new TextBlock
                {
                    Text = $"Showing the first {MaxRenderedPreviewPages} of {totalPages} pages in live preview to keep editing responsive. All {totalPages} pages are included when printing or exporting to PDF/DOCX.",
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 12,
                    Foreground = captionBrush
                }
            });
        }
    }

    private static FlowDocument? CloneFlowDocumentForPagination(FlowDocument source)
    {
        try
        {
            var srcRange = new TextRange(source.ContentStart, source.ContentEnd);
            using var ms = new MemoryStream();
            srcRange.Save(ms, DataFormats.XamlPackage);
            ms.Position = 0;

            var clone = new FlowDocument();
            var dstRange = new TextRange(clone.ContentStart, clone.ContentEnd);
            dstRange.Load(ms, DataFormats.XamlPackage);
            return clone;
        }
        catch
        {
            return null;
        }
    }

    private static string FormatFooterLabel(WriterPageLayout layout, int pageNumber, int totalPages)
    {
        string footer = layout.FooterText ?? string.Empty;
        if (!layout.ShowPageNumbers) return footer;
        string pageTag = $"Page {pageNumber} of {totalPages}";
        return string.IsNullOrWhiteSpace(footer) ? pageTag : $"{footer}  ·  {pageTag}";
    }

    private void OnRefreshPaginationClick(object sender, RoutedEventArgs e)
    {
        SchedulePaginationRebuild(immediate: true);
    }

    private void OnEditorTextChanged(object sender, TextChangedEventArgs e)
    {
        if (_suppressEditorChanged || _viewModel is null) return;
        _viewModel.NotifyActiveDocumentChanged();
        SchedulePaginationRebuild(immediate: false);
    }

    private void OnTabSelectClick(object sender, RoutedEventArgs e)
    {
        if (sender is Button btn && btn.Tag is WriterDocumentTab tab && _viewModel is not null)
            _viewModel.ActiveTab = tab;
    }

    private void OnWriterKeyDown(object sender, KeyEventArgs e)
    {
        if (_viewModel is null) return;
        var ctrl = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        var shift = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift);

        if (ctrl && e.Key == Key.N) { _viewModel.NewDocumentCommand.Execute(null); e.Handled = true; }
        else if (ctrl && e.Key == Key.O) { _viewModel.OpenDocumentCommand.Execute(null); e.Handled = true; }
        else if (ctrl && shift && e.Key == Key.S) { _viewModel.SaveAsDocumentCommand.Execute(null); e.Handled = true; }
        else if (ctrl && e.Key == Key.S) { _viewModel.SaveDocumentCommand.Execute(null); e.Handled = true; }
        else if (ctrl && e.Key == Key.F) { _viewModel.IsFindBarOpen = true; e.Handled = true; }
        else if (ctrl && e.Key == Key.H) { _viewModel.IsFindBarOpen = true; e.Handled = true; }
        else if (ctrl && e.Key == Key.P) { _viewModel.PrintDocumentCommand.Execute(null); e.Handled = true; }
        else if (ctrl && shift && e.Key == Key.E) { _viewModel.ExportPdfCommand.Execute(null); e.Handled = true; }
    }

    // Standard editing commands
    private void OnUndoClick(object sender, RoutedEventArgs e) { EditorBox.Undo(); EditorBox.Focus(); }
    private void OnRedoClick(object sender, RoutedEventArgs e) { EditorBox.Redo(); EditorBox.Focus(); }
    private void OnCutClick(object sender, RoutedEventArgs e) { EditorBox.Cut(); EditorBox.Focus(); }
    private void OnCopyClick(object sender, RoutedEventArgs e) { EditorBox.Copy(); EditorBox.Focus(); }
    private void OnPasteClick(object sender, RoutedEventArgs e) { EditorBox.Paste(); EditorBox.Focus(); }
    private void OnSelectAllClick(object sender, RoutedEventArgs e) { EditorBox.SelectAll(); EditorBox.Focus(); }

    // Heading & Character formatting
    private void OnHeadingStyleChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _viewModel is null) return;
        var para = EditorBox.CaretPosition.Paragraph;
        if (para is null) return;

        switch (_viewModel.SelectedHeadingStyle)
        {
            case "Heading 1":
                para.Tag = "H1";
                para.FontSize = 20 * (96.0 / 72.0);
                para.FontWeight = FontWeights.Bold;
                para.Foreground = new SolidColorBrush(Color.FromRgb(15, 23, 42));
                para.Margin = new Thickness(0, 14, 0, 6);
                para.KeepWithNext = true;
                break;

            case "Heading 2":
                para.Tag = "H2";
                para.FontSize = 15.5 * (96.0 / 72.0);
                para.FontWeight = FontWeights.SemiBold;
                para.Foreground = new SolidColorBrush(Color.FromRgb(30, 41, 59));
                para.Margin = new Thickness(0, 12, 0, 5);
                para.KeepWithNext = true;
                break;

            case "Heading 3":
                para.Tag = "H3";
                para.FontSize = 13 * (96.0 / 72.0);
                para.FontWeight = FontWeights.SemiBold;
                para.Foreground = new SolidColorBrush(Color.FromRgb(51, 65, 85));
                para.Margin = new Thickness(0, 10, 0, 4);
                para.KeepWithNext = true;
                break;

            default:
                para.Tag = null;
                para.FontSize = _viewModel.SelectedFontSizePt * (96.0 / 72.0);
                para.FontWeight = FontWeights.Normal;
                para.Foreground = new SolidColorBrush(Color.FromRgb(17, 24, 39));
                para.Margin = new Thickness(0, 0, 0, _viewModel.SelectedParagraphSpacingPt * (96.0 / 72.0));
                para.KeepWithNext = false;
                break;
        }

        _viewModel.NotifyActiveDocumentChanged();
        SchedulePaginationRebuild(immediate: false);
        EditorBox.Focus();
    }

    private void OnBoldClick(object sender, RoutedEventArgs e)
    {
        EditingCommands.ToggleBold.Execute(null, EditorBox);
        EditorBox.Focus();
    }

    private void OnItalicClick(object sender, RoutedEventArgs e)
    {
        EditingCommands.ToggleItalic.Execute(null, EditorBox);
        EditorBox.Focus();
    }

    private void OnUnderlineClick(object sender, RoutedEventArgs e)
    {
        EditingCommands.ToggleUnderline.Execute(null, EditorBox);
        EditorBox.Focus();
    }

    private void OnStrikethroughClick(object sender, RoutedEventArgs e)
    {
        var sel = EditorBox.Selection;
        var current = sel.GetPropertyValue(Inline.TextDecorationsProperty) as TextDecorationCollection;
        bool hasStrike = current?.Any(d => d.Location == TextDecorationLocation.Strikethrough) ?? false;

        var updated = new TextDecorationCollection();
        if (current is not null)
        {
            foreach (var dec in current)
            {
                if (dec.Location != TextDecorationLocation.Strikethrough)
                    updated.Add(dec);
            }
        }
        if (!hasStrike) updated.Add(TextDecorations.Strikethrough);
        sel.ApplyPropertyValue(Inline.TextDecorationsProperty, updated);
        EditorBox.Focus();
    }

    private void OnFontFamilyChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _viewModel is null) return;
        try
        {
            EditorBox.Selection.ApplyPropertyValue(
                TextElement.FontFamilyProperty,
                new FontFamily(_viewModel.SelectedFontFamily));
            SchedulePaginationRebuild(immediate: false);
        }
        catch { }
    }

    private void OnFontSizeChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _viewModel is null) return;
        EditorBox.Selection.ApplyPropertyValue(
            TextElement.FontSizeProperty,
            _viewModel.SelectedFontSizePt * (96.0 / 72.0));
        SchedulePaginationRebuild(immediate: false);
    }

    private void OnTextColorChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || TextColorCombo.SelectedItem is not ComboBoxItem item || item.Tag is not string hex) return;
        try
        {
            var col = (Color)ColorConverter.ConvertFromString(hex);
            EditorBox.Selection.ApplyPropertyValue(TextElement.ForegroundProperty, new SolidColorBrush(col));
        }
        catch { }
    }

    private void OnHighlightChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || HighlightCombo.SelectedItem is not ComboBoxItem item || item.Tag is not string hex) return;
        try
        {
            var col = hex == "Transparent"
                ? Colors.Transparent
                : (Color)ColorConverter.ConvertFromString(hex);
            EditorBox.Selection.ApplyPropertyValue(TextElement.BackgroundProperty, new SolidColorBrush(col));
        }
        catch { }
    }

    // Paragraph alignment & lists
    private void OnAlignLeftClick(object sender, RoutedEventArgs e) { EditingCommands.AlignLeft.Execute(null, EditorBox); EditorBox.Focus(); }
    private void OnAlignCenterClick(object sender, RoutedEventArgs e) { EditingCommands.AlignCenter.Execute(null, EditorBox); EditorBox.Focus(); }
    private void OnAlignRightClick(object sender, RoutedEventArgs e) { EditingCommands.AlignRight.Execute(null, EditorBox); EditorBox.Focus(); }
    private void OnAlignJustifyClick(object sender, RoutedEventArgs e) { EditingCommands.AlignJustify.Execute(null, EditorBox); EditorBox.Focus(); }
    private void OnBulletListClick(object sender, RoutedEventArgs e) { EditingCommands.ToggleBullets.Execute(null, EditorBox); EditorBox.Focus(); }
    private void OnNumberListClick(object sender, RoutedEventArgs e) { EditingCommands.ToggleNumbering.Execute(null, EditorBox); EditorBox.Focus(); }

    private void OnLineSpacingChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded || _viewModel is null) return;
        var para = EditorBox.CaretPosition.Paragraph;
        if (para is not null)
        {
            double baseSize = para.FontSize > 0 ? para.FontSize : 14.6;
            para.LineHeight = baseSize * _viewModel.SelectedLineSpacing;
            SchedulePaginationRebuild(immediate: false);
        }
    }

    private void OnParagraphSpacingChanged(object sender, TextChangedEventArgs e)
    {
        if (!IsLoaded || _viewModel is null) return;
        var para = EditorBox.CaretPosition.Paragraph;
        if (para is not null)
        {
            para.Margin = new Thickness(
                para.Margin.Left,
                para.Margin.Top,
                para.Margin.Right,
                _viewModel.SelectedParagraphSpacingPt * (96.0 / 72.0));
            SchedulePaginationRebuild(immediate: false);
        }
    }

    // Insert ribbon actions
    private void OnInsertImageClick(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "Insert Image",
            Filter = "Images|*.png;*.jpg;*.jpeg;*.bmp;*.tif;*.tiff;*.webp|All Files|*.*"
        };
        if (dialog.ShowDialog() != true) return;

        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(dialog.FileName);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();
            bmp.Freeze();

            var img = new Image
            {
                Source = bmp,
                MaxWidth = Math.Max(120, EditorBox.Document.PageWidth - EditorBox.Document.PagePadding.Left - EditorBox.Document.PagePadding.Right - 16),
                Stretch = Stretch.Uniform
            };

            var container = new BlockUIContainer(img) { Margin = new Thickness(0, 6, 0, 10) };
            InsertBlockAtCaret(container);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Could not insert image: {ex.Message}", "Insert Image", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void OnInsertTableClick(object sender, RoutedEventArgs e)
    {
        var borderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225));
        var headerBg = new SolidColorBrush(Color.FromRgb(241, 245, 249));
        var table = new Table
        {
            CellSpacing = 0,
            BorderBrush = borderBrush,
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 8, 0, 12)
        };
        for (int c = 0; c < 3; c++)
            table.Columns.Add(new TableColumn { Width = new GridLength(1, GridUnitType.Star) });

        var group = new TableRowGroup();
        for (int r = 0; r < 3; r++)
        {
            bool isHeader = r == 0;
            var row = new TableRow { Tag = isHeader ? "Header" : null };
            for (int c = 0; c < 3; c++)
            {
                var p = new Paragraph(new Run(isHeader ? $"Column {c + 1}" : " ")
                {
                    FontWeight = isHeader ? FontWeights.SemiBold : FontWeights.Normal
                })
                {
                    Margin = new Thickness(0)
                };
                var cell = new TableCell(p)
                {
                    BorderBrush = borderBrush,
                    BorderThickness = new Thickness(0.5),
                    Background = isHeader ? headerBg : Brushes.Transparent,
                    Padding = new Thickness(8, 5, 8, 5)
                };
                row.Cells.Add(cell);
            }
            group.Rows.Add(row);
        }
        table.RowGroups.Add(group);
        InsertBlockAtCaret(table);
    }

    private void OnInsertRuleClick(object sender, RoutedEventArgs e)
    {
        var hr = new Paragraph
        {
            Tag = "HR",
            BorderBrush = new SolidColorBrush(Color.FromRgb(203, 213, 225)),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Margin = new Thickness(0, 8, 0, 12),
            FontSize = 4
        };
        InsertBlockAtCaret(hr);
    }

    private void OnInsertPageBreakClick(object sender, RoutedEventArgs e)
    {
        var nextPara = new Paragraph { BreakPageBefore = true, Margin = new Thickness(0, 0, 0, 8) };
        InsertBlockAtCaret(nextPara);
        EditorBox.CaretPosition = nextPara.ContentStart;
    }

    private void OnInsertDateClick(object sender, RoutedEventArgs e)
    {
        EditorBox.CaretPosition.InsertTextInRun(DateTime.Now.ToString("MMMM d, yyyy"));
        EditorBox.Focus();
    }

    private void InsertBlockAtCaret(Block block)
    {
        var current = EditorBox.CaretPosition.Paragraph;
        if (current is not null && EditorBox.Document.Blocks.Contains(current))
            EditorBox.Document.Blocks.InsertAfter(current, block);
        else
            EditorBox.Document.Blocks.Add(block);

        _viewModel?.NotifyActiveDocumentChanged();
        SchedulePaginationRebuild(immediate: true);
        EditorBox.Focus();
    }

    // Find & Replace
    private void OnFindNextClick(object sender, RoutedEventArgs e)
    {
        if (_viewModel is null || string.IsNullOrEmpty(_viewModel.FindText)) return;
        var found = FindRange(_viewModel.FindText, _lastFindPointer ?? EditorBox.Document.ContentStart, _viewModel.FindMatchCase);
        if (found is null && _lastFindPointer is not null)
        {
            // Wrap around from top once.
            found = FindRange(_viewModel.FindText, EditorBox.Document.ContentStart, _viewModel.FindMatchCase);
        }

        if (found is not null)
        {
            EditorBox.Selection.Select(found.Start, found.End);
            EditorBox.Focus();
            _lastFindPointer = found.End;
        }
        else
        {
            MessageBox.Show($"Could not find \"{_viewModel.FindText}\".", "Find", MessageBoxButton.OK, MessageBoxImage.Information);
        }
    }

    private void OnReplaceClick(object sender, RoutedEventArgs e)
    {
        if (_viewModel is null || string.IsNullOrEmpty(_viewModel.FindText)) return;
        var cmp = _viewModel.FindMatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        if (string.Equals(EditorBox.Selection.Text, _viewModel.FindText, cmp))
        {
            EditorBox.Selection.Text = _viewModel.ReplaceText;
            _viewModel.NotifyActiveDocumentChanged();
        }
        OnFindNextClick(sender, e);
    }

    private void OnReplaceAllClick(object sender, RoutedEventArgs e)
    {
        if (_viewModel is null || string.IsNullOrEmpty(_viewModel.FindText)) return;
        int replaced = 0;
        TextPointer? cursor = EditorBox.Document.ContentStart;
        while (cursor is not null)
        {
            var match = FindRange(_viewModel.FindText, cursor, _viewModel.FindMatchCase);
            if (match is null) break;
            match.Text = _viewModel.ReplaceText;
            cursor = match.End;
            replaced++;
        }
        _viewModel.NotifyActiveDocumentChanged();
        SchedulePaginationRebuild(immediate: true);
        MessageBox.Show($"Replaced {replaced} occurrence{(replaced == 1 ? "" : "s")}.", "Replace All", MessageBoxButton.OK, MessageBoxImage.Information);
    }

    private TextRange? FindRange(string query, TextPointer start, bool matchCase)
    {
        var comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        var pointer = start;
        while (pointer is not null && pointer.CompareTo(EditorBox.Document.ContentEnd) < 0)
        {
            if (pointer.GetPointerContext(LogicalDirection.Forward) == TextPointerContext.Text)
            {
                string runText = pointer.GetTextInRun(LogicalDirection.Forward);
                int idx = runText.IndexOf(query, comparison);
                if (idx >= 0)
                {
                    var matchStart = pointer.GetPositionAtOffset(idx);
                    var matchEnd = matchStart?.GetPositionAtOffset(query.Length);
                    if (matchStart is not null && matchEnd is not null)
                        return new TextRange(matchStart, matchEnd);
                }
            }
            pointer = pointer.GetNextContextPosition(LogicalDirection.Forward);
        }
        return null;
    }
}

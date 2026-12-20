using System.Globalization;
using System.IO;
using System.Printing;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using ApexPrintStudio.Helpers;
using ApexPrintStudio.Models;
using ApexPrintStudio.Printing;

namespace ApexPrintStudio.Writer.Services;

/// <summary>
/// Prints an Apex Writer FlowDocument directly through the existing Apex Print Studio
/// Windows PrintQueue / PrintTicket / XpsDocumentWriter pipeline.
/// </summary>
public sealed class WriterPrintService
{
    public async Task<PrintJobResult> PrintDocumentAsync(
        PrinterInfo printer,
        WriterDocumentTab tab,
        CancellationToken cancellationToken)
    {
        if (!printer.IsAvailable)
            return new PrintJobResult(false, $"Printer '{printer.QueueName}' is currently {printer.StatusText.ToLowerInvariant()}.", 0);

        var tcs = new TaskCompletionSource<PrintJobResult>();

        await Application.Current.Dispatcher.InvokeAsync(() =>
        {
            try
            {
                cancellationToken.ThrowIfCancellationRequested();

                using var server = new LocalPrintServer();
                using var queue = server.GetPrintQueue(printer.QueueName);
                queue.Refresh();

                if (queue.IsOffline || queue.QueueStatus.HasFlag(PrintQueueStatus.Offline))
                {
                    tcs.TrySetResult(new PrintJobResult(false, $"Printer '{printer.QueueName}' is offline.", 0));
                    return;
                }

                var (wMm, hMm) = WriterPaperHelper.GetSizeMm(tab.Layout.PaperSize, tab.Layout.Orientation);
                double pageW = UnitConverter.MmToDip(wMm);
                double pageH = UnitConverter.MmToDip(hMm);

                // Clone FlowDocument via XamlPackage so printing pagination never disturbs live editor state.
                var cloneDoc = CloneFlowDocument(tab.Document);
                cloneDoc.PageWidth = pageW;
                cloneDoc.PageHeight = pageH;
                cloneDoc.ColumnWidth = double.PositiveInfinity;
                cloneDoc.PagePadding = new Thickness(
                    UnitConverter.MmToDip(tab.Layout.MarginLeftMm),
                    UnitConverter.MmToDip(tab.Layout.MarginTopMm + (string.IsNullOrWhiteSpace(tab.Layout.HeaderText) ? 0 : 7)),
                    UnitConverter.MmToDip(tab.Layout.MarginRightMm),
                    UnitConverter.MmToDip(tab.Layout.MarginBottomMm + ((!string.IsNullOrWhiteSpace(tab.Layout.FooterText) || tab.Layout.ShowPageNumbers) ? 8 : 0)));

                var innerPaginator = ((IDocumentPaginatorSource)cloneDoc).DocumentPaginator;
                innerPaginator.PageSize = new Size(pageW, pageH);
                innerPaginator.ComputePageCount();

                var wrappedPaginator = new HeaderFooterPaginator(
                    innerPaginator,
                    pageW,
                    pageH,
                    tab.Layout);

                var delta = new PrintTicket
                {
                    PageOrientation = tab.Layout.Orientation == WriterOrientation.Landscape
                        ? PageOrientation.Landscape
                        : PageOrientation.Portrait,
                    PageMediaSize = MapPaperSize(tab.Layout.PaperSize)
                };

                var ticket = queue.MergeAndValidatePrintTicket(queue.DefaultPrintTicket?.Clone() ?? new PrintTicket(), delta)
                    .ValidatedPrintTicket;

                queue.CurrentJobSettings.Description = $"Apex Writer — {tab.DisplayName}";
                var writer = PrintQueue.CreateXpsDocumentWriter(queue);
                writer.Write(wrappedPaginator, ticket);

                int count = wrappedPaginator.PageCount;
                tcs.TrySetResult(new PrintJobResult(
                    true,
                    $"Sent {count} document page{(count == 1 ? "" : "s")} to {printer.QueueName}.",
                    count));
            }
            catch (OperationCanceledException)
            {
                tcs.TrySetResult(new PrintJobResult(false, "Document print canceled.", 0));
            }
            catch (Exception ex)
            {
                tcs.TrySetResult(new PrintJobResult(false, $"Document printing failed: {ex.Message}", 0));
            }
        });

        return await tcs.Task;
    }

    private static FlowDocument CloneFlowDocument(FlowDocument source)
    {
        using var ms = new MemoryStream();
        var srcRange = new TextRange(source.ContentStart, source.ContentEnd);
        srcRange.Save(ms, DataFormats.XamlPackage);
        ms.Position = 0;

        var copy = new FlowDocument
        {
            Background = Brushes.White,
            Foreground = Brushes.Black
        };
        var dstRange = new TextRange(copy.ContentStart, copy.ContentEnd);
        dstRange.Load(ms, DataFormats.XamlPackage);
        return copy;
    }

    private static PageMediaSize MapPaperSize(WriterPaperSize size) => size switch
    {
        WriterPaperSize.A4 => new PageMediaSize(PageMediaSizeName.ISOA4),
        WriterPaperSize.A3 => new PageMediaSize(PageMediaSizeName.ISOA3),
        WriterPaperSize.A5 => new PageMediaSize(PageMediaSizeName.ISOA5),
        WriterPaperSize.Letter => new PageMediaSize(PageMediaSizeName.NorthAmericaLetter),
        WriterPaperSize.Legal => new PageMediaSize(PageMediaSizeName.NorthAmericaLegal),
        _ => new PageMediaSize(PageMediaSizeName.ISOA4)
    };

    private sealed class HeaderFooterPaginator : DocumentPaginator
    {
        private readonly DocumentPaginator _inner;
        private readonly WriterPageLayout _layout;
        private Size _pageSize;

        public HeaderFooterPaginator(DocumentPaginator inner, double pageW, double pageH, WriterPageLayout layout)
        {
            _inner = inner;
            _layout = layout;
            _pageSize = new Size(pageW, pageH);
        }

        public override bool IsPageCountValid => _inner.IsPageCountValid;
        public override int PageCount => _inner.PageCount;
        public override IDocumentPaginatorSource? Source => _inner.Source;

        public override Size PageSize
        {
            get => _pageSize;
            set
            {
                _pageSize = value;
                _inner.PageSize = value;
            }
        }

        public override DocumentPage GetPage(int pageNumber)
        {
            var basePage = _inner.GetPage(pageNumber);
            var container = new ContainerVisual();
            container.Children.Add(basePage.Visual);

            var overlay = new DrawingVisual();
            using (var dc = overlay.RenderOpen())
            {
                var brush = new SolidColorBrush(Color.FromRgb(100, 116, 139));
                brush.Freeze();
                var typeface = new Typeface("Segoe UI");

                if (!string.IsNullOrWhiteSpace(_layout.HeaderText))
                {
                    var header = new FormattedText(
                        _layout.HeaderText,
                        CultureInfo.CurrentCulture,
                        FlowDirection.LeftToRight,
                        typeface,
                        UnitConverter.PointsToDip(8.5),
                        brush,
                        1.0)
                    {
                        MaxTextWidth = _pageSize.Width,
                        TextAlignment = TextAlignment.Center
                    };
                    dc.DrawText(header, new Point(0, UnitConverter.MmToDip(_layout.MarginTopMm) - 4));
                }

                if (!string.IsNullOrWhiteSpace(_layout.FooterText) || _layout.ShowPageNumbers)
                {
                    string footerText = !string.IsNullOrWhiteSpace(_layout.FooterText) && _layout.ShowPageNumbers
                        ? $"{_layout.FooterText}  ·  Page {pageNumber + 1} of {PageCount}"
                        : _layout.ShowPageNumbers
                            ? $"Page {pageNumber + 1} of {PageCount}"
                            : _layout.FooterText;

                    var footer = new FormattedText(
                        footerText,
                        CultureInfo.CurrentCulture,
                        FlowDirection.LeftToRight,
                        typeface,
                        UnitConverter.PointsToDip(8.5),
                        brush,
                        1.0)
                    {
                        MaxTextWidth = _pageSize.Width,
                        TextAlignment = TextAlignment.Center
                    };
                    dc.DrawText(footer, new Point(0, _pageSize.Height - UnitConverter.MmToDip(_layout.MarginBottomMm) + 2));
                }
            }

            container.Children.Add(overlay);
            return new DocumentPage(container, _pageSize, new Rect(_pageSize), new Rect(_pageSize));
        }
    }
}

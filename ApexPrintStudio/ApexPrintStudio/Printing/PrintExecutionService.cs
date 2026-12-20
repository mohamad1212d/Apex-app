using System.Printing;
using System.Windows;
using ApexPrintStudio.ImageProcessing;
using ApexPrintStudio.Models;

namespace ApexPrintStudio.Printing;

public sealed record PrintJobResult(bool Succeeded, string Message, int PagesSent);

public sealed class PrintExecutionService
{
    private readonly ImageLoaderService _imageLoader;

    public PrintExecutionService(ImageLoaderService imageLoader)
    {
        _imageLoader = imageLoader;
    }

    /// <summary>
    /// Submits a real Windows print job via PrintQueue + XpsDocumentWriter.
    /// Never reports success unless the spooler accepts the document without error.
    /// </summary>
    public async Task<PrintJobResult> SubmitPrintJobAsync(
        PrinterInfo printer,
        IReadOnlyList<ImageItem> images,
        PrintSettings settings,
        IProgress<(int CurrentPage, int TotalPages, string Status)> progress,
        CancellationToken cancellationToken)
    {
        if (images.Count == 0)
            return new PrintJobResult(false, "No images are loaded to print.", 0);

        if (!printer.IsAvailable)
            return new PrintJobResult(false, $"Printer '{printer.QueueName}' is currently {printer.StatusText.ToLowerInvariant()}.", 0);

        var pages = PrintLayoutEngine.BuildPages(images, settings, printer.SupportedPaperSizes);
        if (pages.Count == 0)
            return new PrintJobResult(false, "Failed to compute print pages.", 0);

        progress.Report((0, pages.Count, $"Connecting to {printer.QueueName}…"));

        try
        {
            using var server = new LocalPrintServer();
            using var queue = server.GetPrintQueue(printer.QueueName);
            queue.Refresh();

            if (queue.IsOffline || queue.QueueStatus.HasFlag(PrintQueueStatus.Offline))
                return new PrintJobResult(false, $"Printer '{printer.QueueName}' is offline.", 0);

            if (queue.QueueStatus.HasFlag(PrintQueueStatus.PaperOut))
                return new PrintJobResult(false, $"Printer '{printer.QueueName}' is out of paper.", 0);

            if (queue.QueueStatus.HasFlag(PrintQueueStatus.PaperJam))
                return new PrintJobResult(false, $"Printer '{printer.QueueName}' reports a paper jam.", 0);

            var ticket = BuildValidatedPrintTicket(queue, settings, pages[0], printer.SupportedPaperSizes);

            // Submit via STA dispatcher because WPF DrawingVisual/XpsDocumentWriter requires STA thread affinity.
            var tcs = new TaskCompletionSource<PrintJobResult>();

            await Application.Current.Dispatcher.InvokeAsync(() =>
            {
                try
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        tcs.TrySetResult(new PrintJobResult(false, "Print job canceled before submission.", 0));
                        return;
                    }

                    queue.CurrentJobSettings.Description = $"Apex Print Studio ({images.Count} image{(images.Count == 1 ? "" : "s")})";
                    var writer = PrintQueue.CreateXpsDocumentWriter(queue);

                    var paginator = new ApexDocumentPaginator(
                        pages,
                        settings,
                        _imageLoader,
                        (current, total) =>
                        {
                            cancellationToken.ThrowIfCancellationRequested();
                            progress.Report((current, total, $"Rendering page {current} of {total}…"));
                        });

                    writer.Write(paginator, ticket);
                    tcs.TrySetResult(new PrintJobResult(
                        true,
                        $"Sent {pages.Count} page{(pages.Count == 1 ? "" : "s")} ({settings.Copies} cop{(settings.Copies == 1 ? "y" : "ies")}) to {printer.QueueName}.",
                        pages.Count));
                }
                catch (OperationCanceledException)
                {
                    tcs.TrySetResult(new PrintJobResult(false, "Print job was canceled.", 0));
                }
                catch (PrintJobException ex)
                {
                    tcs.TrySetResult(new PrintJobResult(false, $"Print spooler error: {ex.Message}", 0));
                }
                catch (Exception ex)
                {
                    tcs.TrySetResult(new PrintJobResult(false, $"Printing failed: {ex.Message}", 0));
                }
            });

            return await tcs.Task;
        }
        catch (Exception ex)
        {
            return new PrintJobResult(false, $"Could not access printer '{printer.QueueName}': {ex.Message}", 0);
        }
    }

    private static PrintTicket BuildValidatedPrintTicket(
        PrintQueue queue,
        PrintSettings settings,
        PageLayoutModel firstPage,
        IReadOnlyList<PaperSizeOption> paperSizes)
    {
        var baseTicket = queue.DefaultPrintTicket?.Clone() ?? new PrintTicket();
        var delta = new PrintTicket
        {
            CopyCount = Math.Clamp(settings.Copies, 1, 999),
            OutputColor = settings.ColorMode == PrintColorMode.Grayscale
                ? OutputColor.Grayscale
                : OutputColor.Color,
            PageOrientation = firstPage.IsLandscape
                ? PageOrientation.Landscape
                : PageOrientation.Portrait,
            PageMediaSize = ResolvePageMediaSize(settings, firstPage, paperSizes),
            PageResolution = ResolvePageResolution(queue, settings.Quality)
        };

        var validation = queue.MergeAndValidatePrintTicket(baseTicket, delta);
        return validation.ValidatedPrintTicket;
    }

    private static PageMediaSize ResolvePageMediaSize(
        PrintSettings settings,
        PageLayoutModel firstPage,
        IReadOnlyList<PaperSizeOption> paperSizes)
    {
        var option = paperSizes.FirstOrDefault(s =>
            string.Equals(s.Id, settings.PaperSizeId, StringComparison.OrdinalIgnoreCase));

        if (option?.MediaSizeName is { } mediaName && mediaName != PageMediaSizeName.Unknown)
        {
            return new PageMediaSize(mediaName);
        }

        // Always pass portrait base dimensions alongside PageOrientation.
        double wDip = Math.Min(firstPage.PageWidthDip, firstPage.PageHeightDip);
        double hDip = Math.Max(firstPage.PageWidthDip, firstPage.PageHeightDip);
        return new PageMediaSize(wDip, hDip);
    }

    private static PageResolution? ResolvePageResolution(PrintQueue queue, PrintQualityOption quality)
    {
        try
        {
            var caps = queue.GetPrintCapabilities();
            if (caps.PageResolutionCapability is null || caps.PageResolutionCapability.Count == 0)
                return null;

            PageQualitativeResolution target = quality switch
            {
                PrintQualityOption.Draft => PageQualitativeResolution.Draft,
                PrintQualityOption.Normal => PageQualitativeResolution.Normal,
                PrintQualityOption.High or PrintQualityOption.Photo => PageQualitativeResolution.High,
                _ => PageQualitativeResolution.Normal
            };

            return caps.PageResolutionCapability.FirstOrDefault(r => r.QualitativeResolution == target)
                ?? (quality == PrintQualityOption.Photo
                    ? caps.PageResolutionCapability.OrderByDescending(r => r.X ?? 0).FirstOrDefault()
                    : null);
        }
        catch
        {
            return null;
        }
    }
}

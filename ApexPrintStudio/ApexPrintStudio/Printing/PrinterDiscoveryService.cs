using System.Printing;
using ApexPrintStudio.Helpers;
using ApexPrintStudio.Models;

namespace ApexPrintStudio.Printing;

public sealed class PrinterDiscoveryService
{
    public Task<IReadOnlyList<PrinterInfo>> DiscoverPrintersAsync(CancellationToken cancellationToken = default)
    {
        return Task.Run<IReadOnlyList<PrinterInfo>>(() =>
        {
            var printers = new List<PrinterInfo>();

            using var server = new LocalPrintServer();
            string? defaultQueueName = null;

            try
            {
                using var defaultQueue = server.DefaultPrintQueue;
                defaultQueueName = defaultQueue?.Name;
            }
            catch
            {
                // System may have no default printer configured.
            }

            var enumeratedTypes = new[]
            {
                EnumeratedPrintQueueTypes.Local,
                EnumeratedPrintQueueTypes.Connections
            };

            using var queues = server.GetPrintQueues(enumeratedTypes);
            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var queue in queues)
            {
                cancellationToken.ThrowIfCancellationRequested();

                try
                {
                    using (queue)
                    {
                        if (!seenNames.Add(queue.Name)) continue;

                        var info = BuildPrinterInfo(queue, defaultQueueName);
                        printers.Add(info);
                    }
                }
                catch
                {
                    // Skip broken/inaccessible queues without breaking enumeration.
                }
            }

            return printers
                .OrderByDescending(p => p.IsDefault)
                .ThenBy(p => p.QueueName, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
        }, cancellationToken);
    }

    private static PrinterInfo BuildPrinterInfo(PrintQueue queue, string? defaultQueueName)
    {
        bool isAvailable = true;
        string statusText = "Ready";

        try
        {
            queue.Refresh();
            var status = queue.QueueStatus;

            if (status.HasFlag(PrintQueueStatus.Offline) || queue.IsOffline)
            {
                isAvailable = false;
                statusText = "Offline";
            }
            else if (status.HasFlag(PrintQueueStatus.PaperJam))
            {
                isAvailable = false;
                statusText = "Paper jam";
            }
            else if (status.HasFlag(PrintQueueStatus.PaperOut))
            {
                isAvailable = false;
                statusText = "Out of paper";
            }
            else if (status.HasFlag(PrintQueueStatus.DoorOpen))
            {
                isAvailable = false;
                statusText = "Cover open";
            }
            else if (status.HasFlag(PrintQueueStatus.Error) || queue.IsInError)
            {
                isAvailable = false;
                statusText = "Error";
            }
            else if (status.HasFlag(PrintQueueStatus.Paused) || queue.IsPaused)
            {
                statusText = "Paused";
            }
            else if (status.HasFlag(PrintQueueStatus.Printing) || queue.IsPrinting)
            {
                statusText = "Printing";
            }
            else if (status.HasFlag(PrintQueueStatus.NotAvailable))
            {
                isAvailable = false;
                statusText = "Unavailable";
            }
            else if (status.HasFlag(PrintQueueStatus.TonerLow))
            {
                statusText = "Toner low";
            }
        }
        catch
        {
            statusText = "Status unavailable";
        }

        bool supportsColor = true;
        var paperSizes = new List<PaperSizeOption>(PaperSizeOption.StandardSizes);
        var supportedQualities = new HashSet<PrintQualityOption> { PrintQualityOption.Normal };

        try
        {
            var caps = queue.GetPrintCapabilities();
            if (caps.OutputColorCapability is not null && caps.OutputColorCapability.Count > 0)
            {
                supportsColor = caps.OutputColorCapability.Contains(OutputColor.Color);
            }

            if (caps.PageMediaSizeCapability is not null && caps.PageMediaSizeCapability.Count > 0)
            {
                foreach (var media in caps.PageMediaSizeCapability)
                {
                    if (!media.Width.HasValue || !media.Height.HasValue) continue;
                    double wMm = Math.Round(UnitConverter.DipToMm(media.Width.Value), 1);
                    double hMm = Math.Round(UnitConverter.DipToMm(media.Height.Value), 1);
                    if (wMm < 25 || hMm < 25) continue;

                    bool alreadyPresent = paperSizes.Any(s =>
                        !s.IsCustom &&
                        ((Math.Abs(s.WidthMm - wMm) < 2 && Math.Abs(s.HeightMm - hMm) < 2) ||
                         (Math.Abs(s.WidthMm - hMm) < 2 && Math.Abs(s.HeightMm - wMm) < 2)));

                    if (!alreadyPresent && media.PageMediaSizeName.HasValue)
                    {
                        var friendlyName = FormatMediaSizeName(media.PageMediaSizeName.Value, wMm, hMm);
                        paperSizes.Insert(paperSizes.Count - 1, new PaperSizeOption(
                            id: $"Printer_{media.PageMediaSizeName.Value}",
                            displayName: friendlyName,
                            widthMm: wMm,
                            heightMm: hMm,
                            mediaSizeName: media.PageMediaSizeName.Value,
                            isPrinterReported: true));
                    }
                }
            }

            if (caps.PageResolutionCapability is not null && caps.PageResolutionCapability.Count > 0)
            {
                foreach (var res in caps.PageResolutionCapability)
                {
                    switch (res.QualitativeResolution)
                    {
                        case PageQualitativeResolution.Draft:
                            supportedQualities.Add(PrintQualityOption.Draft);
                            break;
                        case PageQualitativeResolution.Normal:
                            supportedQualities.Add(PrintQualityOption.Normal);
                            break;
                        case PageQualitativeResolution.High:
                            supportedQualities.Add(PrintQualityOption.High);
                            break;
                        default:
                            if (res.X >= 1200) supportedQualities.Add(PrintQualityOption.Photo);
                            else if (res.X >= 600) supportedQualities.Add(PrintQualityOption.High);
                            break;
                    }
                }
            }
            else
            {
                supportedQualities.Add(PrintQualityOption.Draft);
                supportedQualities.Add(PrintQualityOption.High);
                supportedQualities.Add(PrintQualityOption.Photo);
            }
        }
        catch
        {
            // Keep safe defaults when a printer driver blocks capability queries.
            supportedQualities.Add(PrintQualityOption.Draft);
            supportedQualities.Add(PrintQualityOption.High);
            supportedQualities.Add(PrintQualityOption.Photo);
        }

        string driverName = string.Empty;
        string portName = string.Empty;
        bool isNetwork = false;

        try { driverName = queue.QueueDriver?.Name ?? string.Empty; } catch { }
        try { portName = queue.QueuePort?.Name ?? string.Empty; } catch { }
        try { isNetwork = queue.IsShared || queue.FullName.StartsWith(@"\\", StringComparison.Ordinal); } catch { }

        return new PrinterInfo
        {
            QueueName = queue.Name,
            FullName = queue.FullName,
            DriverName = driverName,
            PortName = portName,
            StatusText = statusText,
            IsDefault = string.Equals(queue.Name, defaultQueueName, StringComparison.OrdinalIgnoreCase),
            IsAvailable = isAvailable,
            IsNetwork = isNetwork,
            SupportsColor = supportsColor,
            SupportedPaperSizes = paperSizes,
            SupportedQualities = supportedQualities.OrderBy(q => (int)q).ToList()
        };
    }

    private static string FormatMediaSizeName(PageMediaSizeName name, double wMm, double hMm)
    {
        var raw = name.ToString()
            .Replace("ISO", "ISO ")
            .Replace("NorthAmerica", "US ")
            .Replace("Japan", "JP ");
        return string.IsNullOrWhiteSpace(raw) ? $"{wMm:0.#}×{hMm:0.#} mm" : raw;
    }
}

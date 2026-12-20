using System.IO;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Markup;
using ApexPrintStudio.Models;

namespace ApexPrintStudio.Writer.Services;

/// <summary>
/// Saves and loads native .apxdoc packages (ZIP with metadata.json + lossless FlowDocument XAML),
/// plus RTF, TXT, and DOCX delegation with graceful handling for unsupported extensions.
/// </summary>
public sealed class WriterDocumentService
{
    public static readonly HashSet<string> SupportedOpenExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".apxdoc", ".docx", ".rtf", ".txt"
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly DocxService _docxService = new();

    public WriterDocumentTab CreateBlankDocument(string displayName = "Document 1")
    {
        var doc = new FlowDocument
        {
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
            FontSize = 11.0 * (96.0 / 72.0),
            Foreground = System.Windows.Media.Brushes.Black,
            Background = System.Windows.Media.Brushes.White
        };
        doc.Blocks.Add(new Paragraph { Margin = new Thickness(0, 0, 0, 8), LineHeight = 18.5 });

        var tab = new WriterDocumentTab(doc, displayName);
        tab.RefreshCounts();
        tab.IsDirty = false;
        return tab;
    }

    public WriterDocumentTab OpenDocument(string filePath)
    {
        if (!File.Exists(filePath))
            throw new FileNotFoundException($"Document not found: {filePath}", filePath);

        var ext = Path.GetExtension(filePath);
        if (!SupportedOpenExtensions.Contains(ext))
        {
            throw new NotSupportedException(
                $"The file format '{ext}' is not supported by Apex Writer. Supported formats are .apxdoc, .docx, .rtf, and .txt.");
        }

        WriterDocumentTab tab = ext.ToLowerInvariant() switch
        {
            ".apxdoc" => LoadApxDoc(filePath),
            ".docx" => _docxService.ImportDocx(filePath),
            ".rtf" => LoadRtf(filePath),
            ".txt" => LoadPlainText(filePath),
            _ => throw new NotSupportedException($"Unsupported format: {ext}")
        };

        tab.FilePath = filePath;
        tab.Layout.ApplyToFlowDocument(tab.Document);
        tab.RefreshCounts();
        tab.IsDirty = false;
        return tab;
    }

    public void SaveDocument(WriterDocumentTab tab, string filePath)
    {
        var ext = Path.GetExtension(filePath);
        tab.Metadata.ModifiedUtc = DateTime.UtcNow;

        switch (ext.ToLowerInvariant())
        {
            case ".apxdoc":
                SaveApxDoc(tab, filePath);
                break;
            case ".docx":
                _docxService.ExportDocx(tab, filePath);
                break;
            case ".rtf":
                SaveRtf(tab, filePath);
                break;
            case ".txt":
                SavePlainText(tab, filePath);
                break;
            default:
                throw new NotSupportedException(
                    $"Cannot save as '{ext}'. Choose .apxdoc, .docx, .rtf, or .txt.");
        }

        tab.FilePath = filePath;
        tab.IsDirty = false;
    }

    private static void SaveApxDoc(WriterDocumentTab tab, string filePath)
    {
        var tempPath = filePath + ".tmp";
        var manifest = new ApxDocManifest
        {
            FormatVersion = 1,
            Metadata = new ApxDocMetadataDto
            {
                Title = tab.Metadata.Title,
                Author = tab.Metadata.Author,
                Subject = tab.Metadata.Subject,
                Keywords = tab.Metadata.Keywords,
                CreatedUtc = tab.Metadata.CreatedUtc,
                ModifiedUtc = tab.Metadata.ModifiedUtc
            },
            Layout = new ApxDocLayoutDto
            {
                PaperSize = tab.Layout.PaperSize,
                Orientation = tab.Layout.Orientation,
                MarginTopMm = tab.Layout.MarginTopMm,
                MarginBottomMm = tab.Layout.MarginBottomMm,
                MarginLeftMm = tab.Layout.MarginLeftMm,
                MarginRightMm = tab.Layout.MarginRightMm,
                HeaderText = tab.Layout.HeaderText,
                FooterText = tab.Layout.FooterText,
                ShowPageNumbers = tab.Layout.ShowPageNumbers,
                DefaultLineSpacing = tab.Layout.DefaultLineSpacing,
                DefaultParagraphSpacingPt = tab.Layout.DefaultParagraphSpacingPt
            }
        };

        using (var fs = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            var metaEntry = zip.CreateEntry("metadata.json", CompressionLevel.Optimal);
            using (var metaStream = metaEntry.Open())
            {
                var json = JsonSerializer.Serialize(manifest, JsonOptions);
                var bytes = Encoding.UTF8.GetBytes(json);
                metaStream.Write(bytes, 0, bytes.Length);
            }

            var contentEntry = zip.CreateEntry("content.xaml", CompressionLevel.Optimal);
            using (var contentStream = contentEntry.Open())
            {
                var range = new TextRange(tab.Document.ContentStart, tab.Document.ContentEnd);
                range.Save(contentStream, DataFormats.XamlPackage);
            }
        }

        File.Move(tempPath, filePath, overwrite: true);
    }

    private static WriterDocumentTab LoadApxDoc(string filePath)
    {
        using var fs = File.OpenRead(filePath);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Read);

        var metaEntry = zip.GetEntry("metadata.json")
            ?? throw new InvalidDataException("Invalid .apxdoc file: missing metadata.json.");
        var contentEntry = zip.GetEntry("content.xaml")
            ?? throw new InvalidDataException("Invalid .apxdoc file: missing content.xaml.");

        ApxDocManifest? manifest;
        using (var metaStream = metaEntry.Open())
        {
            manifest = JsonSerializer.Deserialize<ApxDocManifest>(metaStream, JsonOptions);
        }

        var doc = new FlowDocument
        {
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
            FontSize = 11.0 * (96.0 / 72.0),
            Foreground = System.Windows.Media.Brushes.Black,
            Background = System.Windows.Media.Brushes.White
        };

        using (var contentStream = contentEntry.Open())
        using (var buffer = new MemoryStream())
        {
            contentStream.CopyTo(buffer);
            buffer.Position = 0;
            var range = new TextRange(doc.ContentStart, doc.ContentEnd);
            try
            {
                range.Load(buffer, DataFormats.XamlPackage);
            }
            catch
            {
                // Fallback if content.xaml was written as raw XAML FlowDocument text
                buffer.Position = 0;
                if (XamlReader.Load(buffer) is FlowDocument rawDoc)
                    doc = rawDoc;
            }
        }

        var title = manifest?.Metadata?.Title ?? Path.GetFileNameWithoutExtension(filePath);
        var tab = new WriterDocumentTab(doc, title);

        if (manifest?.Metadata is { } m)
        {
            tab.Metadata.Title = m.Title;
            tab.Metadata.Author = m.Author;
            tab.Metadata.Subject = m.Subject;
            tab.Metadata.Keywords = m.Keywords;
            tab.Metadata.CreatedUtc = m.CreatedUtc;
            tab.Metadata.ModifiedUtc = m.ModifiedUtc;
        }

        if (manifest?.Layout is { } l)
        {
            tab.Layout.PaperSize = l.PaperSize;
            tab.Layout.Orientation = l.Orientation;
            tab.Layout.MarginTopMm = l.MarginTopMm;
            tab.Layout.MarginBottomMm = l.MarginBottomMm;
            tab.Layout.MarginLeftMm = l.MarginLeftMm;
            tab.Layout.MarginRightMm = l.MarginRightMm;
            tab.Layout.HeaderText = l.HeaderText ?? string.Empty;
            tab.Layout.FooterText = l.FooterText ?? string.Empty;
            tab.Layout.ShowPageNumbers = l.ShowPageNumbers;
            tab.Layout.DefaultLineSpacing = l.DefaultLineSpacing;
            tab.Layout.DefaultParagraphSpacingPt = l.DefaultParagraphSpacingPt;
        }

        return tab;
    }

    private static WriterDocumentTab LoadRtf(string filePath)
    {
        var doc = new FlowDocument
        {
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
            FontSize = 11.0 * (96.0 / 72.0),
            Background = System.Windows.Media.Brushes.White,
            Foreground = System.Windows.Media.Brushes.Black
        };

        using (var fs = File.OpenRead(filePath))
        {
            var range = new TextRange(doc.ContentStart, doc.ContentEnd);
            range.Load(fs, DataFormats.Rtf);
        }

        return new WriterDocumentTab(doc, Path.GetFileNameWithoutExtension(filePath));
    }

    private static void SaveRtf(WriterDocumentTab tab, string filePath)
    {
        using var fs = new FileStream(filePath, FileMode.Create, FileAccess.Write, FileShare.None);
        var range = new TextRange(tab.Document.ContentStart, tab.Document.ContentEnd);
        range.Save(fs, DataFormats.Rtf);
    }

    private static WriterDocumentTab LoadPlainText(string filePath)
    {
        var text = File.ReadAllText(filePath, Encoding.UTF8);
        var doc = new FlowDocument
        {
            FontFamily = new System.Windows.Media.FontFamily("Segoe UI"),
            FontSize = 11.0 * (96.0 / 72.0),
            Background = System.Windows.Media.Brushes.White,
            Foreground = System.Windows.Media.Brushes.Black
        };

        foreach (var line in text.Replace("\r\n", "\n").Split('\n'))
        {
            doc.Blocks.Add(new Paragraph(new Run(line)) { Margin = new Thickness(0, 0, 0, 6) });
        }

        if (doc.Blocks.Count == 0)
            doc.Blocks.Add(new Paragraph());

        return new WriterDocumentTab(doc, Path.GetFileNameWithoutExtension(filePath));
    }

    private static void SavePlainText(WriterDocumentTab tab, string filePath)
    {
        var range = new TextRange(tab.Document.ContentStart, tab.Document.ContentEnd);
        File.WriteAllText(filePath, range.Text ?? string.Empty, Encoding.UTF8);
    }

    private sealed class ApxDocManifest
    {
        public int FormatVersion { get; set; } = 1;
        public ApxDocMetadataDto? Metadata { get; set; }
        public ApxDocLayoutDto? Layout { get; set; }
    }

    private sealed class ApxDocMetadataDto
    {
        public string Title { get; set; } = "Untitled Document";
        public string Author { get; set; } = string.Empty;
        public string Subject { get; set; } = string.Empty;
        public string Keywords { get; set; } = string.Empty;
        public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;
        public DateTime ModifiedUtc { get; set; } = DateTime.UtcNow;
    }

    private sealed class ApxDocLayoutDto
    {
        public WriterPaperSize PaperSize { get; set; } = WriterPaperSize.A4;
        public WriterOrientation Orientation { get; set; } = WriterOrientation.Portrait;
        public double MarginTopMm { get; set; } = 20;
        public double MarginBottomMm { get; set; } = 20;
        public double MarginLeftMm { get; set; } = 22;
        public double MarginRightMm { get; set; } = 22;
        public string? HeaderText { get; set; }
        public string? FooterText { get; set; }
        public bool ShowPageNumbers { get; set; } = true;
        public double DefaultLineSpacing { get; set; } = 1.25;
        public double DefaultParagraphSpacingPt { get; set; } = 8;
    }
}

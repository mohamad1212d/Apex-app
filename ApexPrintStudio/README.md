# Apex Print Studio & Apex Writer

A native Windows desktop suite combining **Apex Print Studio** (professional multi-image printing) and **Apex Writer** (Microsoft Word-inspired document editor with real vector PDF export, full DOCX import/export, and paginated editing), built on **C#**, **.NET 10**, **WPF**, **System.Printing**, **SkiaSharp 4.159.0**, and **DocumentFormat.OpenXml 3.5.1**.

---

## 1. Programming Languages Used

Every language in the repository serves a distinct technical responsibility:

| Language | Primary Files | Responsibility | Why Chosen |
|---|---|---|---|
| **C#** (`.cs`, C# 13 / .NET 10) | `Models/`, `Helpers/`, `Settings/`, `ImageProcessing/`, `Printing/`, `Services/`, `ViewModels/`, `*.xaml.cs`, `Writer/**` | Application logic, MVVM ViewModels, Windows PrintQueue/PrintTicket printing, SkiaSharp decoding & vector PDF export, Open XML DOCX import/export, intermediate document snapshot mapping (`WriterDocSnapshot`), and debounced WPF pagination. | Native language for .NET 10 and WPF with strong static typing, async/await threading, zero-GC-overhead structs, and direct interop with Windows desktop APIs. |
| **XAML** (`.xaml`) | `App.xaml`, `Themes/*.xaml`, `Views/*.xaml`, `Writer/Views/*.xaml` | Declarative Windows UI layout, ribbon toolbars, `ResourceDictionary` dark/light themes, control templates, data bindings, and `InputBindings`. | Official declarative UI markup for WPF with hardware-accelerated rendering, responsive grids, data binding, and clean separation from code-behind logic. |
| **XML / MSBuild** (`.csproj`, `.manifest`) | `ApexPrintStudio.csproj`, `app.manifest` | Project SDK config (`net10.0-windows`, `UseWPF`), NuGet package pins, single-file publish flags, Windows DPI-awareness, and UAC execution level. | Standard Visual Studio and `dotnet` CLI build and Windows executable manifest format. |
| **Visual Studio Solution** (`.sln`) | `ApexPrintStudio.sln` | Solution metadata, build configurations (`Debug`/`Release`), and platform targets (`x64`/`AnyCPU`). | Required for opening and building the solution directly in Visual Studio 2022+. |
| **Markdown** (`.md`) | `README.md` | Technical architecture, language breakdown, build/publish steps, and honest verification notes. | Portable, human-readable repository documentation rendered cleanly on GitHub and in IDEs. |

*(The optional companion web preview workspace used to browse and download this solution ZIP uses **TypeScript / TSX**, **CSS / Tailwind CSS v4**, and **HTML** with React 19, Vite 8, Express 4, and JSZip — separate from the native Windows WPF executable.)*

---

## 2. Frameworks & Libraries

### Native Windows Desktop Suite (`ApexPrintStudio.csproj`)
- **.NET 10 (`net10.0-windows`)** — modern Windows runtime, async I/O, `System.Text.Json`, ZIP compression.
- **WPF (Windows Presentation Foundation)** — desktop windowing, vector UI, `FlowDocument` / `RichTextBox`, `IDocumentPaginatorSource` / `DocumentPageView`, `XpsDocumentWriter`.
- **MVVM Architecture** — custom lightweight `ObservableObject`, `RelayCommand`, and `AsyncRelayCommand` with zero heavy DI framework overhead.
- **Windows Printing APIs (`System.Printing`, `System.Windows.Xps`)** — `LocalPrintServer`, `PrintQueue`, `PrintCapabilities`, `MergeAndValidatePrintTicket`, XPS job spooling.
- **`SkiaSharp` `4.159.0` (MIT)** — multi-format image decoding (`JPG`, `JPEG`, `PNG`, `BMP`, `TIFF`, `WEBP`), EXIF orientation handling, Mitchell cubic resampling (`SKSamplingOptions`), and **native multi-page vector PDF generation** (`SKDocument.CreatePdf`, `SKFont`, `SKDocumentPdfMetadata`).
- **`DocumentFormat.OpenXml` `3.5.1` (MIT)** — Microsoft's official Open XML SDK for real `.docx` import and export (styles, numbering, tables, cell formatting, DrawingML embedded images, headers, footers, `PAGE`/`NUMPAGES` fields, and page setup).

### Companion Source Browser / Download Server (Web Workspace Only)
- React 19, Vite 8, TypeScript, Tailwind CSS v4, Express 4, JSZip, Lucide Icons.

---

## 3. System Architecture

```text
App.xaml / App.xaml.cs  (Entry point, global exception handlers, initial theme load)
 └── MainWindow.xaml(.cs) + MainViewModel  (Shell, theme switcher, workspace toggle, shared PrinterInfo)
      ├── Apex Print Studio Module
      │    ├── ImageProcessing/    (ImageLoaderService, ImageRenderHelper — SkiaSharp + EXIF)
      │    ├── Printing/           (PrinterDiscoveryService, PrintLayoutEngine, ApexDocumentPaginator, PrintExecutionService)
      │    ├── ViewModels/         (MainViewModel, PrintProgressViewModel)
      │    └── Views/              (PrintPreviewControl, PrintProgressWindow, SavePresetWindow)
      │
      └── Apex Writer Module
           ├── Writer/Models/
           │    └── WriterDocumentModel.cs          (Thread-safe IR: WriterDocSnapshot, Paragraph, Run, Table, Row, Cell, Image)
           ├── Writer/Services/
           │    ├── FlowDocumentSnapshotMapper.cs   (STA-thread mapper: live FlowDocument -> WriterDocSnapshot)
           │    ├── PdfExportService.cs             (SkiaSharp vector PDF renderer, cached SKTypeface, multi-page tables + images)
           │    ├── DocxService.cs                  (OpenXML 3.5.1 bidirectional mapper with graceful fallback for unknown nodes)
           │    ├── WriterDocumentService.cs        (.apxdoc ZIP, .docx, .rtf, .txt open/save)
           │    └── WriterPrintService.cs           (Direct XPS printing via Print Studio's PrintQueue/PrintTicket pipeline)
           ├── Writer/ViewModels/
           │    └── WriterViewModel.cs              (Tabs, Ribbon state, Canvas mode, Heading styles, Export/Print commands)
           └── Writer/Views/
                ├── WriterView.xaml(.cs)            (Ribbon, tabs, Find/Replace, Split/Editor/PrintLayout canvas, DocumentPageView)
                ├── DocumentPropertiesWindow.xaml(.cs)
                └── PdfExportProgressWindow.xaml(.cs)

Shared Infrastructure:
 ├── Models/     (Enums, ImageItem, PaperSizeOption, PrinterInfo, PrintLayout, PrintPreset, PrintSettings, WriterModels)
 ├── Helpers/    (ObservableObject, RelayCommand, UnitConverter, Converters, WindowTitleBarHelper)
 ├── Settings/   (SettingsService — atomic JSON persistence in %LocalAppData%\ApexPrintStudio\settings.json)
 ├── Services/   (ThemeService — runtime dark/light switching)
 └── Themes/     (DarkTheme.xaml, LightTheme.xaml, Controls.xaml)
```

### Key Architectural Highlights
- **Unified Intermediate Representation (`WriterDocSnapshot`)**: Exporting a live WPF `FlowDocument` directly from a background thread crashes because WPF objects have STA thread affinity. `FlowDocumentSnapshotMapper` captures a complete, immutable, thread-safe snapshot on the UI thread (including heading levels, inline run styles, lists, tables with column weights/borders/shading/spans/header rows, and PNG-encoded embedded images). Both `PdfExportService` (background thread) and `DocxService` consume this shared IR so PDF and DOCX output stay structurally consistent.
- **Real Vector PDF Engine (`PdfExportService.cs`)**: Uses `SKDocument.CreatePdf` with selectable vector text, cached `SKTypeface` resolution (fallback chain: requested font → `Segoe UI` → `Arial` → `SKTypeface.Default`, never disposing the default singleton), strict margin clipping, wrapped cell text & images, **multi-page table splitting with repeating header rows**, aspect-preserving embedded image scaling, long-token breaking, headers/footers with divider rules, `Page X of Y`, and `SKDocumentPdfMetadata`.
- **Bidirectional DOCX Service (`DocxService.cs`)**: Exports semantic `Heading1`–`Heading3` styles, bullet/decimal numbering, `TableGrid` column widths, borders, cell padding, shading, `GridSpan`, repeating `TableHeader` rows, embedded images via `ImagePart` + DrawingML `DW.Inline` (EMUs), and header/footer `PAGE`/`NUMPAGES` fields. Imports all `body.ChildElements` in true document order (including `SdtBlock` content controls and embedded `A.Blip` drawings), falling back to readable `InnerText` for unsupported Word constructs rather than silently deleting content.
- **True Page-Based Editing Canvas (`WriterView.xaml/.cs`)**: Offers **Split View** (default), **Page Editor**, and **Print Layout** modes. A debounced `DispatcherTimer` (260 ms) clones the live `FlowDocument` via `XamlPackage`, sets exact `PageWidth`, `PageHeight`, and `PagePadding` (`A4`, `A3`, `A5`, `Letter`, `Legal`, Portrait/Landscape), runs WPF's native `IDocumentPaginatorSource.DocumentPaginator.ComputePageCount()`, updates the real page count in the status bar, draws exact horizontal page-break guide lines inside the editor, and renders stacked real `DocumentPageView` sheets with drop shadows, dashed margin guides, headers, footers, and dynamic `Page X of Y` (capped at 60 live preview sheets for large-document responsiveness while printing/exporting all pages).
- **Shortcut Isolation**: Print Studio shortcuts (`O`, `P`, `R`, `Shift+R`, `Delete`, `Left`/`Right`) are scoped strictly to the Print Studio `Grid` so typing in Apex Writer is never intercepted. Apex Writer binds PDF export to `Ctrl+Shift+E` so `Ctrl+E` remains Center Align.

---

## 4. Complete Solution File Tree (53 Files)

```text
ApexPrintStudio/
├── ApexPrintStudio.sln
├── README.md
└── ApexPrintStudio/
    ├── ApexPrintStudio.csproj
    ├── app.manifest
    ├── App.xaml / App.xaml.cs
    ├── Helpers/
    │   ├── Converters.cs
    │   ├── ObservableObject.cs
    │   ├── RelayCommand.cs
    │   ├── UnitConverter.cs
    │   └── WindowTitleBarHelper.cs
    ├── ImageProcessing/
    │   ├── ImageLoaderService.cs
    │   └── ImageRenderHelper.cs
    ├── Models/
    │   ├── Enums.cs
    │   ├── ImageItem.cs
    │   ├── PaperSizeOption.cs
    │   ├── PrintLayout.cs
    │   ├── PrintPreset.cs
    │   ├── PrintSettings.cs
    │   ├── PrinterInfo.cs
    │   └── WriterModels.cs
    ├── Printing/
    │   ├── ApexDocumentPaginator.cs
    │   ├── PrintExecutionService.cs
    │   ├── PrintLayoutEngine.cs
    │   └── PrinterDiscoveryService.cs
    ├── Services/
    │   └── ThemeService.cs
    ├── Settings/
    │   └── SettingsService.cs
    ├── Themes/
    │   ├── Controls.xaml
    │   ├── DarkTheme.xaml
    │   └── LightTheme.xaml
    ├── ViewModels/
    │   ├── MainViewModel.cs
    │   └── PrintProgressViewModel.cs
    ├── Views/
    │   ├── MainWindow.xaml / MainWindow.xaml.cs
    │   ├── PrintPreviewControl.xaml / PrintPreviewControl.xaml.cs
    │   ├── PrintProgressWindow.xaml / PrintProgressWindow.xaml.cs
    │   └── SavePresetWindow.xaml / SavePresetWindow.xaml.cs
    └── Writer/
        ├── Models/
        │   └── WriterDocumentModel.cs
        ├── Services/
        │   ├── DocxService.cs
        │   ├── FlowDocumentSnapshotMapper.cs
        │   ├── PdfExportService.cs
        │   ├── WriterDocumentService.cs
        │   └── WriterPrintService.cs
        ├── ViewModels/
        │   └── WriterViewModel.cs
        └── Views/
            ├── DocumentPropertiesWindow.xaml / DocumentPropertiesWindow.xaml.cs
            ├── PdfExportProgressWindow.xaml / PdfExportProgressWindow.xaml.cs
            └── WriterView.xaml / WriterView.xaml.cs
```

---

## 5. Build, Publish & Deployment Guide

### Prerequisites
- **OS**: Windows 11 x64 or Windows 10 (version 2004+) x64
- **SDK**: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- **IDE (optional)**: Visual Studio 2022 (17.14+) or Visual Studio 2025 with the **.NET desktop development** workload

### Visual Studio Steps
1. Extract the downloaded `ApexPrintStudio-NET10-WPF.zip`.
2. Open `ApexPrintStudio.sln`.
3. Select configuration **Release** and platform **x64**.
4. Right-click the solution → **Restore NuGet Packages** (installs `SkiaSharp 4.159.0` and `DocumentFormat.OpenXml 3.5.1`).
5. Press **Ctrl+Shift+B** to build or **F5** to launch.

### CLI Build & Run
```powershell
dotnet restore
dotnet build -c Release -r win-x64
dotnet run --project ApexPrintStudio\ApexPrintStudio.csproj
```

### Framework-Dependent Single-File Build (smaller EXE, requires .NET 10 Desktop Runtime)
```powershell
dotnet publish ApexPrintStudio\ApexPrintStudio.csproj `
  -c Release `
  -r win-x64 `
  --self-contained false `
  -p:PublishSingleFile=true `
  -o .\publish\win-x64-fd
```

### Self-Contained Distributable Build (bundles .NET 10 runtime + native SkiaSharp libs)
```powershell
dotnet publish ApexPrintStudio\ApexPrintStudio.csproj `
  -c Release `
  -r win-x64 `
  --self-contained true `
  -p:PublishSingleFile=true `
  -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true `
  -o .\publish\win-x64-self-contained

# Optional: package distributable ZIP for end users
Compress-Archive -Path .\publish\win-x64-self-contained\* -DestinationPath .\ApexPrintStudio-win-x64.zip -Force
```

---

## 6. Verification Status & Honest Limitations

### Verified in This Workspace (Linux — Static Audit Only)
- Well-formed XML across all `.xaml`, `.csproj`, and `.manifest` files (`0` parse errors).
- All XAML event handlers (`Click`, `SelectionChanged`, `TextChanged`, `KeyDown`) verified present in paired `.xaml.cs` code-behind files (`0` missing).
- All `WriterView.xaml` data bindings verified against `WriterViewModel.cs` and `WriterModels.cs` (`0` missing).
- Namespace collision audit fixed `CS0104` ambiguity on `System.Windows.Media.Color` vs. `DocumentFormat.OpenXml.Wordprocessing.Color` inside `DocxService.cs` via `WpfColor` alias.
- `PdfExportService.cs` caches `SKTypeface` instances so `SKTypeface.Default` is never disposed and repeated word wrapping stays fast.
- Zero `TODO`/`FIXME`/`NotImplementedException` stubs and zero removed SkiaSharp v2 APIs (`SKFilterQuality`, `paint.TextSize`, etc.).
- Live ZIP packaging verified via `/api/solution/download`.

### Requires Windows 10/11 + .NET 10 SDK Testing
- Native `dotnet build` / `dotnet publish` compilation of `net10.0-windows` WPF target (cannot be executed on Linux).
- Physical and virtual Windows printer spooling (`Microsoft Print to PDF`, inkjet/laser drivers), `PrintCapabilities`, and mixed-orientation driver compliance.
- Interactive rendering and scrolling performance verification of `DocumentPageView` stacked sheets on very large documents (100+ pages).
- Visual round-trip checks of exported `.pdf` files in Adobe Reader / Edge PDF viewer and `.docx` files in Microsoft Word / LibreOffice Writer (including font metric differences, tables spanning pages, and embedded images).

### Known Scope Limits
- **Vertical table `RowSpan` in SkiaSharp PDF export**: Horizontal `ColumnSpan` (`GridSpan`) is supported across PDF and DOCX; vertical `RowSpan` is preserved in the IR (`WriterTableCell.RowSpan`) and native `.apxdoc`/XPS printing, while SkiaSharp PDF table drawing currently lays out rows independently without vertical cell merging.
- **Complex Office XML features**: SmartArt, embedded charts, tracked changes, footnotes/endnotes, comments, and floating absolute-positioned shapes are not visually reconstructed in the WPF editor; unknown body elements fall back gracefully to readable text during DOCX import so content is not silently dropped.
- **Image formats**: Supported formats are `JPG`, `JPEG`, `PNG`, `BMP`, `TIFF`, and `WEBP` (HEIC and camera RAW are not decoded).
- **Borderless printing**: Hardware non-printable margins remain enforced by each Windows printer driver.

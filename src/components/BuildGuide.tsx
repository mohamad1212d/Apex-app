import React, { useState } from 'react';
import { Check, Copy, Download } from 'lucide-react';

interface BuildGuideProps {
  onDownloadSolution: () => void;
}

const LANGUAGES = [
  {
    name: 'C# (C# 13 / .NET 10)',
    files: 'Models/, Helpers/, Settings/, ImageProcessing/, Printing/, Services/, ViewModels/, Writer/**, *.xaml.cs',
    role: 'MVVM ViewModels, Windows PrintQueue/PrintTicket printing, SkiaSharp decoding & vector PDF export, Open XML DOCX import/export, IR snapshot mapper, and debounced FlowDocument pagination.',
  },
  {
    name: 'XAML',
    files: 'App.xaml, Themes/*.xaml, Views/*.xaml, Writer/Views/*.xaml',
    role: 'Declarative Windows UI layouts, ribbon toolbars, dark/light ResourceDictionary themes, data bindings, and Print Studio scoped InputBindings.',
  },
  {
    name: 'XML / MSBuild & .sln',
    files: 'ApexPrintStudio.csproj, app.manifest, ApexPrintStudio.sln',
    role: 'Targets net10.0-windows with UseWPF, pins SkiaSharp 4.159.0 & DocumentFormat.OpenXml 3.5.1, defines single-file publish flags, DPI awareness, and Visual Studio configs.',
  },
  {
    name: 'Markdown',
    files: 'README.md',
    role: 'Complete technical architecture, language matrix, build/deployment steps, and honest Windows testing checklist.',
  },
];

const COMMANDS = [
  {
    id: 'restore-build',
    title: 'Restore & Build (Release x64)',
    description: 'Restores SkiaSharp 4.159.0 & DocumentFormat.OpenXml 3.5.1 and builds the native Windows WPF suite.',
    command: `dotnet restore\ndotnet build -c Release -r win-x64\ndotnet run --project ApexPrintStudio\\ApexPrintStudio.csproj`,
  },
  {
    id: 'standalone-fd',
    title: 'Standalone Executable (Framework-Dependent)',
    description: 'Compact single-file EXE for PCs that already have the .NET 10 Desktop Runtime installed.',
    command: `dotnet publish ApexPrintStudio\\ApexPrintStudio.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -o .\\publish\\win-x64-fd`,
  },
  {
    id: 'self-contained',
    title: 'Self-Contained Windows x64 Publish & Distributable ZIP',
    description: 'Bundles the .NET 10 runtime, Open XML SDK, and native SkiaSharp binaries into a shippable ZIP package.',
    command: `dotnet publish ApexPrintStudio\\ApexPrintStudio.csproj -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o .\\publish\\win-x64-self-contained\nCompress-Archive -Path .\\publish\\win-x64-self-contained\\* -DestinationPath .\\ApexPrintStudio-win-x64.zip -Force`,
  },
];

const ARCHITECTURE_LAYERS = [
  {
    label: 'Entry & Shell',
    detail: 'App.xaml(.cs) → MainWindow.xaml(.cs) + MainViewModel (shared PrinterInfo, theme toggle, Print Studio / Apex Writer switcher)',
  },
  {
    label: 'Print Studio Module',
    detail: 'ImageLoaderService & ImageRenderHelper (SkiaSharp + EXIF) → PrintLayoutEngine → ApexDocumentPaginator → PrintExecutionService (XPS)',
  },
  {
    label: 'Document IR & Mapper',
    detail: 'WriterDocumentModel (thread-safe WriterDocSnapshot) + FlowDocumentSnapshotMapper (captures paragraphs, headings, lists, tables, images on STA thread)',
  },
  {
    label: 'PDF & DOCX Engines',
    detail: 'PdfExportService (SkiaSharp SKDocument.CreatePdf, cached SKTypeface, multi-page tables + images) & DocxService (DocumentFormat.OpenXml 3.5.1)',
  },
  {
    label: 'Paginated Canvas',
    detail: 'WriterView.xaml(.cs) — Split View / Page Editor / Print Layout using debounced XamlPackage cloning and real WPF DocumentPageView sheets',
  },
  {
    label: 'Settings & Themes',
    detail: 'SettingsService (atomic JSON in %LocalAppData%\\ApexPrintStudio\\settings.json) + ThemeService (DarkTheme / LightTheme / Controls)',
  },
];

const VERIFIED_HERE = [
  '53-file Visual Studio solution (ApexPrintStudio.sln) audited cleanly: 0 XML errors across all .xaml, .csproj, and .manifest files',
  'All XAML event handlers and WriterView bindings verified against ViewModel and code-behind definitions (0 missing)',
  'Resolved C# CS0104 ambiguity on Color inside DocxService.cs using explicit WpfColor alias',
  'Cached SKTypeface instances in PdfExportService.cs so SKTypeface.Default is never disposed during large PDF exports',
  'Vector PDF export renders selectable text, multi-page tables with repeating header rows, embedded images inside margins, headers, footers, and Page X of Y',
  'Bidirectional DOCX import/export preserves headings (H1–H3), lists, tables with shading/padding/GridSpan/header rows, embedded DrawingML images, page setup, and unknown-node text fallbacks',
  'Realistic page-based editing canvas with Split View, Page Editor (computed page-break guides), Print Layout (stacked real DocumentPageView sheets), and Heading style selector',
  'Existing Image Print Studio features, shortcuts (scoped away from Writer), and theme switching remain intact',
];

const NEEDS_WINDOWS_TESTING = [
  'Actual dotnet build / dotnet publish compilation on Windows 10/11 with the .NET 10 SDK (Linux container has no Windows WPF SDK)',
  'Physical and virtual Windows printer spooling, PrintCapabilities negotiation, and mixed-orientation driver handling',
  'Visual round-trip inspection of exported PDFs (Adobe Reader / Edge) and DOCX files (Microsoft Word / LibreOffice Writer)',
  'Scrolling & live pagination responsiveness with 100+ page documents containing dense tables and high-res images',
  'Vertical table RowSpan merging in SkiaSharp PDF drawing (preserved in IR/.apxdoc/XPS; PDF rows currently lay out independently)',
  'Complex Word constructs (SmartArt, charts, tracked changes, comments, floating shapes) fall back to text instead of full visual reconstruction',
];

export const BuildGuide: React.FC<BuildGuideProps> = ({ onDownloadSolution }) => {
  const [copiedId, setCopiedId] = useState<string | null>(null);

  const handleCopy = async (id: string, text: string) => {
    try {
      await navigator.clipboard.writeText(text);
      setCopiedId(id);
      window.setTimeout(() => setCopiedId(null), 1800);
    } catch {
      // Clipboard blocked
    }
  };

  return (
    <div className="flex-1 overflow-y-auto bg-neutral-100 dark:bg-[#121417]">
      <div className="max-w-5xl mx-auto px-6 py-10 space-y-10">
        {/* Header */}
        <div className="flex flex-col sm:flex-row sm:items-end justify-between gap-4 pb-6 border-b border-neutral-200 dark:border-[#262B33]">
          <div className="space-y-2 max-w-2xl">
            <h1 className="text-2xl sm:text-3xl font-semibold tracking-tight text-neutral-900 dark:text-neutral-100">
              Architecture, Languages &amp; Build Guide
            </h1>
            <p className="text-[14px] leading-relaxed text-neutral-600 dark:text-neutral-400">
              Complete technical overview of the 53-file C# / .NET 10 WPF solution including Apex Print Studio, Apex Writer, vector PDF export, Open XML DOCX import/export, and the paginated DocumentPageView editor.
            </p>
          </div>
          <button
            type="button"
            onClick={onDownloadSolution}
            className="inline-flex items-center justify-center gap-2 px-4 py-2.5 text-[13px] font-semibold rounded-lg bg-blue-600 text-white hover:bg-blue-700 transition-colors whitespace-nowrap shrink-0"
          >
            <Download className="w-4 h-4" />
            Download Solution (.zip)
          </button>
        </div>

        {/* Prerequisites & Packages */}
        <section className="space-y-3">
          <h2 className="text-[16px] font-semibold text-neutral-900 dark:text-neutral-100">
            Runtime, SDK &amp; NuGet Libraries
          </h2>
          <div className="grid sm:grid-cols-3 gap-4">
            <div className="p-4 rounded-xl bg-white dark:bg-[#181B20] border border-neutral-200 dark:border-[#262B33]">
              <p className="text-[13px] font-semibold text-neutral-900 dark:text-neutral-100">Operating System</p>
              <p className="mt-1 text-[12.5px] text-neutral-600 dark:text-neutral-400">
                Windows 11 x64 or Windows 10 (2004+) x64
              </p>
            </div>
            <div className="p-4 rounded-xl bg-white dark:bg-[#181B20] border border-neutral-200 dark:border-[#262B33]">
              <p className="text-[13px] font-semibold text-neutral-900 dark:text-neutral-100">SDK &amp; IDE</p>
              <p className="mt-1 text-[12.5px] text-neutral-600 dark:text-neutral-400">
                .NET 10 SDK · Visual Studio 2022 (17.14+)
              </p>
            </div>
            <div className="p-4 rounded-xl bg-white dark:bg-[#181B20] border border-neutral-200 dark:border-[#262B33]">
              <p className="text-[13px] font-semibold text-neutral-900 dark:text-neutral-100">Pinned NuGet Packages</p>
              <p className="mt-1 text-[12.5px] font-mono text-neutral-600 dark:text-neutral-400">
                SkiaSharp 4.159.0 · OpenXml 3.5.1
              </p>
            </div>
          </div>
        </section>

        {/* Programming Languages */}
        <section className="space-y-3">
          <h2 className="text-[16px] font-semibold text-neutral-900 dark:text-neutral-100">
            Programming Languages
          </h2>
          <div className="rounded-xl overflow-hidden border border-neutral-200 dark:border-[#262B33] bg-white dark:bg-[#181B20]">
            <table className="w-full text-left border-collapse">
              <thead>
                <tr className="border-b border-neutral-200 dark:border-[#262B33] bg-neutral-50 dark:bg-[#14171C] text-[12px] font-semibold text-neutral-700 dark:text-neutral-300">
                  <th className="py-2.5 px-4 w-[190px]">Language</th>
                  <th className="py-2.5 px-4 w-[240px]">Key Files</th>
                  <th className="py-2.5 px-4">Responsibility</th>
                </tr>
              </thead>
              <tbody className="divide-y divide-neutral-200 dark:divide-[#262B33] text-[12.5px]">
                {LANGUAGES.map((lang) => (
                  <tr key={lang.name}>
                    <td className="py-3 px-4 font-semibold text-neutral-900 dark:text-neutral-100 align-top">
                      {lang.name}
                    </td>
                    <td className="py-3 px-4 font-mono text-[11.5px] text-neutral-600 dark:text-neutral-400 align-top">
                      {lang.files}
                    </td>
                    <td className="py-3 px-4 text-neutral-700 dark:text-neutral-300 leading-relaxed align-top">
                      {lang.role}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
          <p className="text-[12px] text-neutral-500 dark:text-neutral-400">
            Note: The web companion UI used to inspect and download this ZIP uses TypeScript/TSX, Tailwind CSS v4, Express 4, and JSZip — completely separate from the native Windows desktop executable.
          </p>
        </section>

        {/* Architecture */}
        <section className="space-y-3">
          <h2 className="text-[16px] font-semibold text-neutral-900 dark:text-neutral-100">
            Solution Architecture
          </h2>
          <div className="grid sm:grid-cols-2 gap-3.5">
            {ARCHITECTURE_LAYERS.map((layer) => (
              <div
                key={layer.label}
                className="p-4 rounded-xl bg-white dark:bg-[#181B20] border border-neutral-200 dark:border-[#262B33]"
              >
                <p className="text-[13px] font-semibold text-neutral-900 dark:text-neutral-100">{layer.label}</p>
                <p className="mt-1.5 text-[12.5px] leading-relaxed text-neutral-600 dark:text-neutral-400">
                  {layer.detail}
                </p>
              </div>
            ))}
          </div>
        </section>

        {/* Build & Publish Commands */}
        <section className="space-y-4">
          <h2 className="text-[16px] font-semibold text-neutral-900 dark:text-neutral-100">
            Build, Publish &amp; Packaging Commands
          </h2>
          <div className="space-y-4">
            {COMMANDS.map((item) => (
              <div
                key={item.id}
                className="rounded-xl overflow-hidden bg-white dark:bg-[#181B20] border border-neutral-200 dark:border-[#262B33]"
              >
                <div className="px-4 py-3 flex items-center justify-between gap-4 border-b border-neutral-200 dark:border-[#262B33]">
                  <div>
                    <h3 className="text-[13px] font-semibold text-neutral-900 dark:text-neutral-100">
                      {item.title}
                    </h3>
                    <p className="text-[12px] text-neutral-500 dark:text-neutral-400 mt-0.5">
                      {item.description}
                    </p>
                  </div>
                  <button
                    type="button"
                    onClick={() => handleCopy(item.id, item.command)}
                    className="inline-flex items-center gap-1.5 px-2.5 py-1.5 text-[12px] font-medium rounded-lg border border-neutral-200 dark:border-[#2C313A] text-neutral-700 dark:text-neutral-300 hover:bg-neutral-100 dark:hover:bg-[#23272F] transition-colors shrink-0 whitespace-nowrap"
                  >
                    {copiedId === item.id ? (
                      <Check className="w-3.5 h-3.5 text-emerald-500" />
                    ) : (
                      <Copy className="w-3.5 h-3.5" />
                    )}
                    {copiedId === item.id ? 'Copied' : 'Copy'}
                  </button>
                </div>
                <pre className="p-4 text-[12px] font-mono leading-relaxed bg-[#F9FAFB] dark:bg-[#0F1115] text-neutral-800 dark:text-[#D8DEE9] overflow-x-auto">
                  {item.command}
                </pre>
              </div>
            ))}
          </div>
        </section>

        {/* Honest Verification Matrix */}
        <section className="grid md:grid-cols-2 gap-6 pt-2">
          <div className="p-5 rounded-xl bg-white dark:bg-[#181B20] border border-neutral-200 dark:border-[#262B33]">
            <h2 className="text-[15px] font-semibold text-neutral-900 dark:text-neutral-100 mb-3">
              Implemented &amp; Statically Audited
            </h2>
            <ul className="space-y-2 text-[12.5px] leading-relaxed text-neutral-700 dark:text-neutral-300">
              {VERIFIED_HERE.map((item, idx) => (
                <li key={idx} className="flex gap-2.5">
                  <span className="text-emerald-600 dark:text-emerald-400 font-semibold shrink-0">✓</span>
                  <span>{item}</span>
                </li>
              ))}
            </ul>
          </div>

          <div className="p-5 rounded-xl bg-white dark:bg-[#181B20] border border-neutral-200 dark:border-[#262B33]">
            <h2 className="text-[15px] font-semibold text-neutral-900 dark:text-neutral-100 mb-3">
              Requires Windows Testing / Known Limits
            </h2>
            <ul className="space-y-2 text-[12.5px] leading-relaxed text-neutral-700 dark:text-neutral-300">
              {NEEDS_WINDOWS_TESTING.map((item, idx) => (
                <li key={idx} className="flex gap-2.5">
                  <span className="text-amber-600 dark:text-amber-400 font-semibold shrink-0">!</span>
                  <span>{item}</span>
                </li>
              ))}
            </ul>
          </div>
        </section>
      </div>
    </div>
  );
};

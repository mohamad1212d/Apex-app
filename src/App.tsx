import React, { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import {
  ChevronLeft,
  ChevronRight,
  Download,
  FolderOpen,
  ImagePlus,
  Minus,
  Moon,
  Plus,
  Printer,
  RotateCcw,
  RotateCw,
  Sun,
  Trash2,
  Upload,
  X,
} from 'lucide-react';
import { BuildGuide } from './components/BuildGuide';
import { PrintPreviewSheet } from './components/PrintPreviewSheet';
import { SettingsInspector } from './components/SettingsInspector';
import { SourceExplorer } from './components/SourceExplorer';
import {
  AppTab,
  ImageItem,
  PrintPreset,
  PrintSettings,
  ViewportMode,
} from './types/print';
import {
  buildPrintPages,
  formatAspectRatio,
  formatBytes,
} from './utils/layoutEngine';
import {
  loadSavedPresets,
  loadSavedSettings,
  loadSavedTheme,
  savePresets,
  saveSettings,
  saveTheme,
} from './utils/storage';

const SUPPORTED_EXTS = ['.jpg', '.jpeg', '.png', '.bmp', '.tif', '.tiff', '.webp'];

function isSupportedImage(file: File): boolean {
  if (file.type.startsWith('image/')) return true;
  const lower = file.name.toLowerCase();
  return SUPPORTED_EXTS.some((ext) => lower.endsWith(ext));
}

function readImageDimensions(url: string): Promise<{ width: number; height: number }> {
  return new Promise((resolve) => {
    const img = new Image();
    img.onload = () => resolve({ width: img.naturalWidth || 1000, height: img.naturalHeight || 1000 });
    img.onerror = () => resolve({ width: 1000, height: 1000 });
    img.src = url;
  });
}

export default function App() {
  const [activeTab, setActiveTab] = useState<AppTab>('studio');
  const [theme, setTheme] = useState<'dark' | 'light'>(() => loadSavedTheme());
  const [settings, setSettings] = useState<PrintSettings>(() => loadSavedSettings());
  const [presets, setPresets] = useState<PrintPreset[]>(() => loadSavedPresets());

  const [images, setImages] = useState<ImageItem[]>([]);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [viewportMode, setViewportMode] = useState<ViewportMode>('preview');
  const [currentPageIndex, setCurrentPageIndex] = useState(0);
  const [inspectorZoom, setInspectorZoom] = useState(1);
  const [isDraggingFiles, setIsDraggingFiles] = useState(false);
  const [draggedImageId, setDraggedImageId] = useState<string | null>(null);
  const [dragOverImageId, setDragOverImageId] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  const fileInputRef = useRef<HTMLInputElement | null>(null);
  const folderInputRef = useRef<HTMLInputElement | null>(null);
  const previewContainerRef = useRef<HTMLDivElement | null>(null);
  const [containerSize, setContainerSize] = useState({ width: 760, height: 560 });

  // Sync Tailwind v4 .dark class on <html>
  useEffect(() => {
    const root = document.documentElement;
    if (theme === 'dark') root.classList.add('dark');
    else root.classList.remove('dark');
    saveTheme(theme);
  }, [theme]);

  useEffect(() => {
    saveSettings(settings);
  }, [settings]);

  useEffect(() => {
    savePresets(presets);
  }, [presets]);

  // Keep preview sheet accurately scaled inside center viewport
  useEffect(() => {
    const el = previewContainerRef.current;
    if (!el) return;
    const observer = new ResizeObserver((entries) => {
      for (const entry of entries) {
        setContainerSize({
          width: entry.contentRect.width,
          height: entry.contentRect.height,
        });
      }
    });
    observer.observe(el);
    return () => observer.disconnect();
  }, [activeTab, viewportMode]);

  // Cleanup object URLs on unmount
  const imagesRef = useRef<ImageItem[]>([]);
  imagesRef.current = images;
  useEffect(() => {
    return () => {
      imagesRef.current.forEach((img) => URL.revokeObjectURL(img.url));
    };
  }, []);

  const flashNotice = useCallback((msg: string) => {
    setNotice(msg);
    window.setTimeout(() => {
      setNotice((curr) => (curr === msg ? null : curr));
    }, 3200);
  }, []);

  const selectedImage = useMemo(
    () => images.find((i) => i.id === selectedId) ?? images[0] ?? null,
    [images, selectedId]
  );

  const pages = useMemo(() => buildPrintPages(images, settings), [images, settings]);

  useEffect(() => {
    if (pages.length === 0) {
      setCurrentPageIndex(0);
    } else if (currentPageIndex >= pages.length) {
      setCurrentPageIndex(pages.length - 1);
    }
  }, [pages.length, currentPageIndex]);

  const currentPage = pages[currentPageIndex] ?? null;

  const previewScalePxPerMm = useMemo(() => {
    if (!currentPage) return 2;
    const padX = 64;
    const padY = 76;
    const availW = Math.max(180, containerSize.width - padX);
    const availH = Math.max(180, containerSize.height - padY);
    return Math.max(0.45, Math.min(availW / currentPage.pageWidthMm, availH / currentPage.pageHeightMm));
  }, [currentPage, containerSize]);

  const importFiles = useCallback(
    async (fileList: FileList | File[]) => {
      const files = Array.from(fileList).filter(isSupportedImage);
      if (files.length === 0) {
        flashNotice('No supported images found (JPG, JPEG, PNG, BMP, TIFF, WEBP).');
        return;
      }

      const created: ImageItem[] = [];
      for (const file of files) {
        const url = URL.createObjectURL(file);
        const dims = await readImageDimensions(url);
        const dateStr = new Date(file.lastModified || Date.now()).toISOString().slice(0, 10);
        created.push({
          id: `${Date.now()}-${Math.random().toString(36).slice(2, 9)}`,
          name: file.name,
          url,
          fileSizeBytes: file.size,
          fileDate: dateStr,
          width: dims.width,
          height: dims.height,
          rotation: 0,
          caption: '',
          mimeType: file.type || 'image/*',
        });
      }

      setImages((prev) => {
        const next = [...prev, ...created];
        return next;
      });
      setSelectedId((prev) => prev ?? created[0].id);
      flashNotice(`Imported ${created.length} image${created.length === 1 ? '' : 's'}.`);
    },
    [flashNotice]
  );

  const removeImage = useCallback((id: string) => {
    setImages((prev) => {
      const idx = prev.findIndex((item) => item.id === id);
      if (idx === -1) return prev;
      URL.revokeObjectURL(prev[idx].url);
      const next = prev.filter((item) => item.id !== id);
      setSelectedId((curr) => {
        if (curr !== id) return curr;
        return next[Math.min(idx, next.length - 1)]?.id ?? null;
      });
      return next;
    });
  }, []);

  const clearAllImages = useCallback(() => {
    setImages((prev) => {
      prev.forEach((img) => URL.revokeObjectURL(img.url));
      return [];
    });
    setSelectedId(null);
    setCurrentPageIndex(0);
    flashNotice('Cleared image queue.');
  }, [flashNotice]);

  const rotateSelected = useCallback(
    (delta: number) => {
      if (!selectedImage) return;
      setImages((prev) =>
        prev.map((item) =>
          item.id === selectedImage.id
            ? { ...item, rotation: (((item.rotation + delta) % 360) + 360) % 360 }
            : item
        )
      );
    },
    [selectedImage]
  );

  const autoOrientAll = useCallback(() => {
    if (images.length === 0) return;
    if (settings.orientation === 'auto') {
      flashNotice('Auto orientation is active on page layout.');
      return;
    }
    const wantLandscape = settings.orientation === 'landscape';
    let rotated = 0;
    setImages((prev) =>
      prev.map((item) => {
        const swap = item.rotation % 180 !== 0;
        const effW = swap ? item.height : item.width;
        const effH = swap ? item.width : item.height;
        const isLandscape = effW >= effH;
        if (isLandscape !== wantLandscape) {
          rotated += 1;
          return { ...item, rotation: (item.rotation + 90) % 360 };
        }
        return item;
      })
    );
    flashNotice(
      rotated > 0
        ? `Rotated ${rotated} image${rotated === 1 ? '' : 's'} to match ${settings.orientation}.`
        : `All images already match ${settings.orientation}.`
    );
  }, [images.length, settings.orientation, flashNotice]);

  const updateSettings = useCallback((patch: Partial<PrintSettings>) => {
    setSettings((prev) => ({ ...prev, ...patch }));
  }, []);

  const handleSavePreset = useCallback(
    (name: string) => {
      const preset: PrintPreset = {
        id: `preset-${Date.now()}`,
        name,
        createdAt: new Date().toISOString().slice(0, 10),
        settings: { ...settings },
      };
      setPresets((prev) => [...prev, preset]);
      flashNotice(`Saved preset "${name}".`);
    },
    [settings, flashNotice]
  );

  const handleLoadPreset = useCallback(
    (preset: PrintPreset) => {
      setSettings({ ...preset.settings });
      flashNotice(`Applied preset "${preset.name}".`);
    },
    [flashNotice]
  );

  const handleDeletePreset = useCallback(
    (id: string) => {
      setPresets((prev) => prev.filter((p) => p.id !== id));
      flashNotice('Preset deleted.');
    },
    [flashNotice]
  );

  const handleCaptionChange = useCallback((id: string, caption: string) => {
    setImages((prev) => prev.map((img) => (img.id === id ? { ...img, caption } : img)));
  }, []);

  const handleDownloadSolution = useCallback(() => {
    const a = document.createElement('a');
    a.href = '/api/solution/download';
    a.download = 'ApexPrintStudio-NET10-WPF.zip';
    document.body.appendChild(a);
    a.click();
    a.remove();
    flashNotice('Downloading ApexPrintStudio-NET10-WPF.zip…');
  }, [flashNotice]);

  const handlePrint = useCallback(() => {
    if (images.length === 0) return;
    window.print();
  }, [images.length]);

  // Keyboard shortcuts
  useEffect(() => {
    const onKeyDown = (e: KeyboardEvent) => {
      const tag = (e.target as HTMLElement | null)?.tagName;
      const inInput = tag === 'INPUT' || tag === 'TEXTAREA' || tag === 'SELECT';

      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'o') {
        e.preventDefault();
        fileInputRef.current?.click();
        return;
      }
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'p') {
        e.preventDefault();
        if (images.length > 0) window.print();
        return;
      }
      if (inInput || activeTab !== 'studio') return;

      if (e.key.toLowerCase() === 'r') {
        e.preventDefault();
        rotateSelected(e.shiftKey ? -90 : 90);
      } else if (e.key === 'Delete' && selectedImage) {
        e.preventDefault();
        removeImage(selectedImage.id);
      } else if (e.key === 'ArrowLeft') {
        setCurrentPageIndex((p) => Math.max(0, p - 1));
      } else if (e.key === 'ArrowRight') {
        setCurrentPageIndex((p) => Math.min(Math.max(0, pages.length - 1), p + 1));
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [activeTab, images.length, pages.length, removeImage, rotateSelected, selectedImage]);

  // Window drag-and-drop import
  const handleDragOver = (e: React.DragEvent) => {
    if (e.dataTransfer.types.includes('Files')) {
      e.preventDefault();
      if (!isDraggingFiles) setIsDraggingFiles(true);
    }
  };

  const handleDragLeave = (e: React.DragEvent) => {
    if (e.currentTarget === e.target) setIsDraggingFiles(false);
  };

  const handleDrop = async (e: React.DragEvent) => {
    e.preventDefault();
    setIsDraggingFiles(false);
    if (e.dataTransfer.files && e.dataTransfer.files.length > 0) {
      setActiveTab('studio');
      await importFiles(e.dataTransfer.files);
    }
  };

  // Thumbnail queue reorder handlers
  const handleThumbDrop = (targetId: string) => {
    if (!draggedImageId || draggedImageId === targetId) {
      setDraggedImageId(null);
      setDragOverImageId(null);
      return;
    }
    setImages((prev) => {
      const from = prev.findIndex((i) => i.id === draggedImageId);
      const to = prev.findIndex((i) => i.id === targetId);
      if (from === -1 || to === -1) return prev;
      const copy = [...prev];
      const [moved] = copy.splice(from, 1);
      copy.splice(to, 0, moved);
      return copy;
    });
    setDraggedImageId(null);
    setDragOverImageId(null);
  };

  const effInspectorDims = useMemo(() => {
    if (!selectedImage) return null;
    const swap = selectedImage.rotation % 180 !== 0;
    return {
      w: swap ? selectedImage.height : selectedImage.width,
      h: swap ? selectedImage.width : selectedImage.height,
    };
  }, [selectedImage]);

  return (
    <>
      <div
        className="no-print h-screen flex flex-col bg-neutral-100 dark:bg-[#121417] text-neutral-900 dark:text-[#ECEFF4] overflow-hidden"
        onDragOver={handleDragOver}
        onDragLeave={handleDragLeave}
        onDrop={handleDrop}
      >
        {/* Hidden file/folder inputs */}
        <input
          ref={fileInputRef}
          type="file"
          multiple
          accept=".jpg,.jpeg,.png,.bmp,.tif,.tiff,.webp,image/*"
          className="hidden"
          onChange={(e) => {
            if (e.target.files) importFiles(e.target.files);
            e.target.value = '';
          }}
        />
        <input
          ref={folderInputRef}
          type="file"
          multiple
          className="hidden"
          {...({ webkitdirectory: '', directory: '' } as React.InputHTMLAttributes<HTMLInputElement>)}
          onChange={(e) => {
            if (e.target.files) importFiles(e.target.files);
            e.target.value = '';
          }}
        />

        {/* 3-Zone Top Bar */}
        <header className="h-14 shrink-0 px-5 flex items-center justify-between gap-8 border-b border-neutral-200 dark:border-[#262B33] bg-white dark:bg-[#181B20]">
          <a
            href="#studio"
            onClick={(e) => {
              e.preventDefault();
              setActiveTab('studio');
            }}
            className="text-[15px] font-semibold tracking-tight text-neutral-900 dark:text-white whitespace-nowrap shrink-0"
          >
            Apex Print Studio
          </a>

          <nav className="flex items-center gap-6 text-[13px] font-medium">
            {([
              ['studio', 'Studio'],
              ['source', 'Source Code'],
              ['guide', 'Build Guide'],
            ] as const).map(([tab, label]) => (
              <button
                key={tab}
                type="button"
                onClick={() => setActiveTab(tab)}
                className={`py-1 transition-colors whitespace-nowrap shrink-0 border-b-2 ${
                  activeTab === tab
                    ? 'border-blue-600 text-neutral-900 dark:text-white'
                    : 'border-transparent text-neutral-500 dark:text-neutral-400 hover:text-neutral-900 dark:hover:text-neutral-100'
                }`}
              >
                {label}
              </button>
            ))}
          </nav>

          <div className="flex items-center shrink-0">
            <button
              type="button"
              onClick={handleDownloadSolution}
              className="inline-flex items-center gap-2 px-4 py-2 text-[12.5px] font-semibold rounded-lg bg-blue-600 text-white hover:bg-blue-700 transition-colors whitespace-nowrap shrink-0"
            >
              <Download className="w-3.5 h-3.5" />
              Download Solution
            </button>
          </div>
        </header>

        {/* Active View Content */}
        {activeTab === 'source' && <SourceExplorer onDownloadSolution={handleDownloadSolution} />}
        {activeTab === 'guide' && <BuildGuide onDownloadSolution={handleDownloadSolution} />}

        {activeTab === 'studio' && (
          <div className="flex-1 flex flex-col min-h-0 overflow-hidden">
            {/* Workspace Sub-Toolbar */}
            <div className="h-12 shrink-0 px-4 flex items-center justify-between gap-4 border-b border-neutral-200 dark:border-[#262B33] bg-neutral-50 dark:bg-[#15181D]">
              <div className="flex items-center gap-1 p-1 rounded-lg bg-neutral-200/70 dark:bg-[#20242B]">
                <button
                  type="button"
                  onClick={() => setViewportMode('preview')}
                  className={`px-3 py-1 text-[12px] font-medium rounded-md transition-colors whitespace-nowrap shrink-0 ${
                    viewportMode === 'preview'
                      ? 'bg-white dark:bg-[#2C313A] text-neutral-900 dark:text-white shadow-sm'
                      : 'text-neutral-600 dark:text-neutral-400 hover:text-neutral-900 dark:hover:text-white'
                  }`}
                >
                  Print Preview
                </button>
                <button
                  type="button"
                  onClick={() => setViewportMode('inspector')}
                  className={`px-3 py-1 text-[12px] font-medium rounded-md transition-colors whitespace-nowrap shrink-0 ${
                    viewportMode === 'inspector'
                      ? 'bg-white dark:bg-[#2C313A] text-neutral-900 dark:text-white shadow-sm'
                      : 'text-neutral-600 dark:text-neutral-400 hover:text-neutral-900 dark:hover:text-white'
                  }`}
                >
                  Image Inspector
                </button>
              </div>

              <div className="flex items-center gap-2 shrink-0">
                <button
                  type="button"
                  onClick={() => setTheme((t) => (t === 'dark' ? 'light' : 'dark'))}
                  className="inline-flex items-center gap-1.5 px-2.5 py-1.5 text-[12px] font-medium rounded-lg border border-neutral-200 dark:border-[#2C313A] bg-white dark:bg-[#1C2026] text-neutral-700 dark:text-neutral-300 hover:bg-neutral-100 dark:hover:bg-[#252A33] transition-colors whitespace-nowrap shrink-0"
                >
                  {theme === 'dark' ? <Sun className="w-3.5 h-3.5" /> : <Moon className="w-3.5 h-3.5" />}
                  {theme === 'dark' ? 'Light' : 'Dark'}
                </button>
                <button
                  type="button"
                  onClick={handlePrint}
                  disabled={images.length === 0}
                  className="inline-flex items-center gap-1.5 px-3.5 py-1.5 text-[12px] font-semibold rounded-lg bg-neutral-900 dark:bg-white text-white dark:text-neutral-900 hover:opacity-90 disabled:opacity-40 transition-opacity whitespace-nowrap shrink-0"
                >
                  <Printer className="w-3.5 h-3.5" />
                  Print Pages
                </button>
              </div>
            </div>

            {/* 3-Pane Desktop Studio */}
            <div className="flex-1 flex flex-col lg:flex-row min-h-0 overflow-hidden">
              {/* LEFT: Image Import & Thumbnail Queue */}
              <aside className="w-full lg:w-[290px] xl:w-[310px] shrink-0 flex flex-col border-b lg:border-b-0 lg:border-r border-neutral-200 dark:border-[#262B33] bg-white dark:bg-[#181B20] max-h-[280px] lg:max-h-none">
                <div className="p-3.5 border-b border-neutral-200 dark:border-[#262B33] space-y-2.5">
                  <div className="flex items-center justify-between gap-2">
                    <h2 className="text-[13px] font-semibold text-neutral-900 dark:text-neutral-100">
                      Images
                    </h2>
                    <span className="text-[11.5px] tabular-nums text-neutral-500 dark:text-neutral-400">
                      {images.length === 1 ? '1 loaded' : `${images.length} loaded`}
                    </span>
                  </div>
                  <div className="grid grid-cols-2 gap-2">
                    <button
                      type="button"
                      onClick={() => fileInputRef.current?.click()}
                      className="inline-flex items-center justify-center gap-1.5 px-2.5 py-1.5 text-[12px] font-medium rounded-lg border border-neutral-200 dark:border-[#2C313A] bg-neutral-50 dark:bg-[#21252C] text-neutral-800 dark:text-neutral-200 hover:bg-neutral-100 dark:hover:bg-[#2B303A] transition-colors whitespace-nowrap"
                    >
                      <ImagePlus className="w-3.5 h-3.5" />
                      Import Images
                    </button>
                    <button
                      type="button"
                      onClick={() => folderInputRef.current?.click()}
                      className="inline-flex items-center justify-center gap-1.5 px-2.5 py-1.5 text-[12px] font-medium rounded-lg border border-neutral-200 dark:border-[#2C313A] bg-neutral-50 dark:bg-[#21252C] text-neutral-800 dark:text-neutral-200 hover:bg-neutral-100 dark:hover:bg-[#2B303A] transition-colors whitespace-nowrap"
                    >
                      <FolderOpen className="w-3.5 h-3.5" />
                      Import Folder
                    </button>
                  </div>
                </div>

                <div className="flex-1 overflow-y-auto p-3">
                  {images.length === 0 ? (
                    <button
                      type="button"
                      onClick={() => fileInputRef.current?.click()}
                      className="w-full h-full min-h-[160px] flex flex-col items-center justify-center gap-2 rounded-xl border border-dashed border-neutral-300 dark:border-[#343A46] bg-neutral-50 dark:bg-[#14171C] px-4 py-8 text-center hover:border-blue-500/70 transition-colors"
                    >
                      <Upload className="w-6 h-6 text-neutral-400 dark:text-neutral-500" />
                      <span className="text-[13px] font-semibold text-neutral-800 dark:text-neutral-200">
                        Drop images here
                      </span>
                      <span className="text-[11.5px] text-neutral-500 dark:text-neutral-400">
                        JPG, JPEG, PNG, BMP, TIFF, WEBP
                      </span>
                    </button>
                  ) : (
                    <div className="space-y-1.5">
                      {images.map((item) => {
                        const isSelected = selectedImage?.id === item.id;
                        const isDragOver = dragOverImageId === item.id;
                        return (
                          <div
                            key={item.id}
                            draggable
                            onDragStart={() => setDraggedImageId(item.id)}
                            onDragEnd={() => {
                              setDraggedImageId(null);
                              setDragOverImageId(null);
                            }}
                            onDragOver={(e) => {
                              if (draggedImageId && draggedImageId !== item.id) {
                                e.preventDefault();
                                setDragOverImageId(item.id);
                              }
                            }}
                            onDrop={(e) => {
                              e.stopPropagation();
                              handleThumbDrop(item.id);
                            }}
                            onClick={() => setSelectedId(item.id)}
                            className={`group flex items-center gap-2.5 p-2 rounded-lg border cursor-pointer transition-colors ${
                              isSelected
                                ? 'bg-blue-600/10 border-blue-500/60'
                                : 'bg-neutral-50 dark:bg-[#14171C] border-neutral-200/80 dark:border-[#252A33] hover:bg-neutral-100 dark:hover:bg-[#1F242C]'
                            } ${isDragOver ? 'ring-2 ring-blue-500' : ''}`}
                          >
                            <div className="w-11 h-11 rounded-md overflow-hidden shrink-0 bg-neutral-200 dark:bg-[#0E1013] flex items-center justify-center">
                              <img
                                src={item.url}
                                alt={item.name}
                                referrerPolicy="no-referrer"
                                draggable={false}
                                className="w-full h-full object-cover"
                                style={{ transform: `rotate(${item.rotation}deg)` }}
                              />
                            </div>
                            <div className="min-w-0 flex-1">
                              <p className="text-[12px] font-medium truncate text-neutral-900 dark:text-neutral-100">
                                {item.name}
                              </p>
                              <p className="text-[11px] font-mono tabular-nums text-neutral-500 dark:text-neutral-400">
                                {item.width}×{item.height} · {formatBytes(item.fileSizeBytes)}
                              </p>
                            </div>
                            <button
                              type="button"
                              aria-label={`Remove ${item.name}`}
                              onClick={(e) => {
                                e.stopPropagation();
                                removeImage(item.id);
                              }}
                              className="p-1 rounded-md text-neutral-400 hover:text-red-500 hover:bg-neutral-200/70 dark:hover:bg-white/10 transition-colors shrink-0"
                            >
                              <X className="w-3.5 h-3.5" />
                            </button>
                          </div>
                        );
                      })}
                    </div>
                  )}
                </div>

                <div className="p-3 border-t border-neutral-200 dark:border-[#262B33] flex items-center gap-2">
                  <button
                    type="button"
                    disabled={images.length === 0}
                    onClick={autoOrientAll}
                    className="flex-1 px-2.5 py-1.5 text-[12px] font-medium rounded-lg border border-neutral-200 dark:border-[#2C313A] bg-neutral-50 dark:bg-[#21252C] text-neutral-700 dark:text-neutral-200 hover:bg-neutral-100 dark:hover:bg-[#2A2F38] disabled:opacity-40 transition-colors whitespace-nowrap"
                  >
                    Auto-Orient All
                  </button>
                  <button
                    type="button"
                    disabled={images.length === 0}
                    onClick={clearAllImages}
                    aria-label="Clear all images"
                    className="inline-flex items-center gap-1 px-2.5 py-1.5 text-[12px] font-medium rounded-lg text-neutral-500 hover:text-red-500 hover:bg-neutral-100 dark:hover:bg-[#252A33] disabled:opacity-40 transition-colors whitespace-nowrap shrink-0"
                  >
                    <Trash2 className="w-3.5 h-3.5" />
                    Clear
                  </button>
                </div>
              </aside>

              {/* CENTER: Live Print Preview / Image Inspector */}
              <main className="flex-1 flex flex-col min-w-0 min-h-0 bg-neutral-200/60 dark:bg-[#101216]">
                <div
                  ref={previewContainerRef}
                  className="flex-1 overflow-auto flex items-center justify-center p-6"
                >
                  {images.length === 0 ? (
                    <div className="max-w-md text-center space-y-3">
                      <h1 className="text-xl font-semibold tracking-tight text-neutral-800 dark:text-neutral-200">
                        Ready to lay out your photos
                      </h1>
                      <p className="text-[13.5px] leading-relaxed text-neutral-600 dark:text-neutral-400">
                        Drag and drop images anywhere into this workspace, or click Import Images to compose real multi-page print sheets with exact margins, grids, and scaling.
                      </p>
                      <button
                        type="button"
                        onClick={() => fileInputRef.current?.click()}
                        className="inline-flex items-center gap-2 px-4 py-2 text-[13px] font-semibold rounded-lg bg-blue-600 text-white hover:bg-blue-700 transition-colors mt-1"
                      >
                        <ImagePlus className="w-4 h-4" />
                        Choose Images
                      </button>
                    </div>
                  ) : viewportMode === 'preview' && currentPage ? (
                    <div className="flex flex-col items-center gap-3">
                      <PrintPreviewSheet
                        page={currentPage}
                        settings={settings}
                        scalePxPerMm={previewScalePxPerMm}
                      />
                      <p className="text-[11.5px] font-mono tabular-nums text-neutral-600 dark:text-neutral-400">
                        {currentPage.pageWidthMm} × {currentPage.pageHeightMm} mm ·{' '}
                        {currentPage.isLandscape ? 'Landscape' : 'Portrait'} ·{' '}
                        {currentPage.placements.length}{' '}
                        {currentPage.placements.length === 1 ? 'image' : 'images'} on sheet
                      </p>
                    </div>
                  ) : selectedImage && effInspectorDims ? (
                    <div className="flex flex-col items-center justify-center gap-4 w-full h-full overflow-auto">
                      <div className="flex items-center justify-center overflow-auto max-w-full max-h-full p-2">
                        <img
                          src={selectedImage.url}
                          alt={selectedImage.name}
                          referrerPolicy="no-referrer"
                          className="rounded-md shadow-xl transition-transform duration-150 object-contain"
                          style={{
                            maxHeight: inspectorZoom === 1 ? '62vh' : 'none',
                            maxWidth: inspectorZoom === 1 ? '100%' : 'none',
                            width: inspectorZoom === 1 ? 'auto' : `${inspectorZoom * 480}px`,
                            transform: `rotate(${selectedImage.rotation}deg)`,
                            filter: settings.colorMode === 'grayscale' ? 'grayscale(100%)' : undefined,
                          }}
                        />
                      </div>
                      <p className="text-[12px] font-mono tabular-nums text-neutral-600 dark:text-neutral-400">
                        {selectedImage.name} · {effInspectorDims.w} × {effInspectorDims.h} px ·{' '}
                        Aspect {formatAspectRatio(effInspectorDims.w, effInspectorDims.h)} ·{' '}
                        {selectedImage.rotation}°
                      </p>
                    </div>
                  ) : null}
                </div>

                {/* Bottom Viewport Control Strip */}
                <div className="h-12 shrink-0 px-4 flex items-center justify-between gap-4 border-t border-neutral-200 dark:border-[#262B33] bg-white dark:bg-[#181B20]">
                  <div className="flex items-center gap-1.5 min-w-0">
                    <button
                      type="button"
                      disabled={!selectedImage}
                      onClick={() => rotateSelected(-90)}
                      className="inline-flex items-center gap-1 px-2.5 py-1.5 text-[12px] font-medium rounded-lg text-neutral-700 dark:text-neutral-300 hover:bg-neutral-100 dark:hover:bg-[#23272F] disabled:opacity-40 whitespace-nowrap"
                    >
                      <RotateCcw className="w-3.5 h-3.5" />
                      Rotate Left
                    </button>
                    <button
                      type="button"
                      disabled={!selectedImage}
                      onClick={() => rotateSelected(90)}
                      className="inline-flex items-center gap-1 px-2.5 py-1.5 text-[12px] font-medium rounded-lg text-neutral-700 dark:text-neutral-300 hover:bg-neutral-100 dark:hover:bg-[#23272F] disabled:opacity-40 whitespace-nowrap"
                    >
                      <RotateCw className="w-3.5 h-3.5" />
                      Rotate Right
                    </button>
                    {notice && (
                      <span className="ml-3 text-[12px] text-neutral-500 dark:text-neutral-400 truncate">
                        {notice}
                      </span>
                    )}
                  </div>

                  {viewportMode === 'preview' ? (
                    <div className="flex items-center gap-2 shrink-0">
                      <button
                        type="button"
                        disabled={currentPageIndex <= 0}
                        onClick={() => setCurrentPageIndex((p) => Math.max(0, p - 1))}
                        aria-label="Previous page"
                        className="p-1.5 rounded-lg border border-neutral-200 dark:border-[#2C313A] text-neutral-700 dark:text-neutral-300 hover:bg-neutral-100 dark:hover:bg-[#23272F] disabled:opacity-35"
                      >
                        <ChevronLeft className="w-4 h-4" />
                      </button>
                      <span className="text-[12px] font-mono tabular-nums text-neutral-700 dark:text-neutral-300 min-w-[54px] text-center">
                        {pages.length === 0 ? '0 / 0' : `${currentPageIndex + 1} / ${pages.length}`}
                      </span>
                      <button
                        type="button"
                        disabled={currentPageIndex >= pages.length - 1}
                        onClick={() => setCurrentPageIndex((p) => Math.min(pages.length - 1, p + 1))}
                        aria-label="Next page"
                        className="p-1.5 rounded-lg border border-neutral-200 dark:border-[#2C313A] text-neutral-700 dark:text-neutral-300 hover:bg-neutral-100 dark:hover:bg-[#23272F] disabled:opacity-35"
                      >
                        <ChevronRight className="w-4 h-4" />
                      </button>
                    </div>
                  ) : (
                    <div className="flex items-center gap-1.5 shrink-0">
                      <button
                        type="button"
                        onClick={() => setInspectorZoom((z) => Math.max(0.25, Number((z - 0.25).toFixed(2))))}
                        aria-label="Zoom out"
                        className="p-1.5 rounded-lg border border-neutral-200 dark:border-[#2C313A] text-neutral-700 dark:text-neutral-300 hover:bg-neutral-100 dark:hover:bg-[#23272F]"
                      >
                        <Minus className="w-3.5 h-3.5" />
                      </button>
                      <span className="text-[12px] font-mono tabular-nums text-neutral-700 dark:text-neutral-300 min-w-[46px] text-center">
                        {Math.round(inspectorZoom * 100)}%
                      </span>
                      <button
                        type="button"
                        onClick={() => setInspectorZoom((z) => Math.min(4, Number((z + 0.25).toFixed(2))))}
                        aria-label="Zoom in"
                        className="p-1.5 rounded-lg border border-neutral-200 dark:border-[#2C313A] text-neutral-700 dark:text-neutral-300 hover:bg-neutral-100 dark:hover:bg-[#23272F]"
                      >
                        <Plus className="w-3.5 h-3.5" />
                      </button>
                      <button
                        type="button"
                        onClick={() => setInspectorZoom(1)}
                        className="px-2.5 py-1 text-[12px] font-medium rounded-lg text-neutral-600 dark:text-neutral-400 hover:bg-neutral-100 dark:hover:bg-[#23272F]"
                      >
                        Fit
                      </button>
                    </div>
                  )}
                </div>
              </main>

              {/* RIGHT: Settings Inspector */}
              <SettingsInspector
                settings={settings}
                onChange={updateSettings}
                presets={presets}
                onLoadPreset={handleLoadPreset}
                onSavePreset={handleSavePreset}
                onDeletePreset={handleDeletePreset}
                selectedImage={selectedImage}
                onCaptionChange={handleCaptionChange}
              />
            </div>
          </div>
        )}

        {/* Drag-and-Drop Overlay */}
        {isDraggingFiles && (
          <div className="pointer-events-none fixed inset-0 z-50 flex items-center justify-center bg-blue-600/15 backdrop-blur-[2px] border-4 border-dashed border-blue-500">
            <div className="px-6 py-4 rounded-xl bg-white dark:bg-[#181B20] shadow-2xl text-center">
              <p className="text-[16px] font-semibold text-neutral-900 dark:text-white">
                Drop images to add to queue
              </p>
              <p className="text-[12.5px] text-neutral-500 dark:text-neutral-400 mt-1">
                JPG, JPEG, PNG, BMP, TIFF, WEBP
              </p>
            </div>
          </div>
        )}
      </div>

      {/* Real @media print output rendered in exact physical mm units */}
      <div className="print-only-container">
        {pages.map((page) => (
          <PrintPreviewSheet
            key={page.pageIndex}
            page={page}
            settings={settings}
            forPrint
          />
        ))}
      </div>
    </>
  );
}

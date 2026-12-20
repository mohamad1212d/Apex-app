import React, { useState } from 'react';
import { Trash2, Save } from 'lucide-react';
import {
  ColorMode,
  ImageItem,
  ImageScaleMode,
  LayoutMode,
  OrientationMode,
  PAPER_SIZES,
  PrintPreset,
  PrintSettings,
  QualityMode,
} from '../types/print';

interface SettingsInspectorProps {
  settings: PrintSettings;
  onChange: (patch: Partial<PrintSettings>) => void;
  presets: PrintPreset[];
  onLoadPreset: (preset: PrintPreset) => void;
  onSavePreset: (name: string) => void;
  onDeletePreset: (id: string) => void;
  selectedImage: ImageItem | null;
  onCaptionChange: (id: string, caption: string) => void;
}

const inputCls =
  'w-full px-2.5 py-1.5 text-[12px] rounded-lg bg-neutral-100 dark:bg-[#121417] border border-neutral-200 dark:border-[#2C313A] text-neutral-900 dark:text-neutral-100 focus:outline-none focus:border-blue-500 tabular-nums';

const selectCls =
  'w-full px-2.5 py-1.5 text-[12px] rounded-lg bg-neutral-100 dark:bg-[#121417] border border-neutral-200 dark:border-[#2C313A] text-neutral-900 dark:text-neutral-100 focus:outline-none focus:border-blue-500';

const labelCls = 'text-[11.5px] font-medium text-neutral-600 dark:text-neutral-400';

const sectionCls =
  'text-[12px] font-semibold text-neutral-900 dark:text-neutral-100 pb-1.5 border-b border-neutral-200 dark:border-[#262B33]';

export const SettingsInspector: React.FC<SettingsInspectorProps> = ({
  settings,
  onChange,
  presets,
  onLoadPreset,
  onSavePreset,
  onDeletePreset,
  selectedImage,
  onCaptionChange,
}) => {
  const [selectedPresetId, setSelectedPresetId] = useState<string>(presets[0]?.id ?? '');
  const [savingPreset, setSavingPreset] = useState(false);
  const [presetName, setPresetName] = useState('');

  const handleSavePresetSubmit = (e: React.FormEvent) => {
    e.preventDefault();
    const trimmed = presetName.trim();
    if (!trimmed) return;
    onSavePreset(trimmed);
    setPresetName('');
    setSavingPreset(false);
  };

  const activePreset = presets.find((p) => p.id === selectedPresetId) ?? presets[0] ?? null;

  return (
    <aside className="w-full lg:w-[330px] xl:w-[350px] shrink-0 overflow-y-auto border-t lg:border-t-0 lg:border-l border-neutral-200 dark:border-[#262B33] bg-white dark:bg-[#181B20] p-4 space-y-5">
      {/* Printer Target Notice */}
      <section className="space-y-2">
        <h2 className={sectionCls}>Output Destination</h2>
        <p className="text-[12px] leading-relaxed text-neutral-600 dark:text-neutral-400">
          Browser print dialog is active in this web workbench. Native Windows{' '}
          <span className="font-mono text-[11px] text-neutral-800 dark:text-neutral-200">PrintQueue</span>{' '}
          enumeration, driver status, and{' '}
          <span className="font-mono text-[11px] text-neutral-800 dark:text-neutral-200">PrintTicket</span>{' '}
          submission are in the downloadable .NET 10 WPF project.
        </p>
      </section>

      {/* Presets */}
      <section className="space-y-2.5">
        <div className="flex items-center justify-between border-b border-neutral-200 dark:border-[#262B33] pb-1.5">
          <h2 className="text-[12px] font-semibold text-neutral-900 dark:text-neutral-100">
            Printing Presets
          </h2>
          <button
            type="button"
            onClick={() => setSavingPreset((v) => !v)}
            className="inline-flex items-center gap-1 text-[11.5px] font-medium text-blue-600 dark:text-blue-400 hover:underline whitespace-nowrap shrink-0"
          >
            <Save className="w-3 h-3" />
            Save current
          </button>
        </div>

        {savingPreset && (
          <form onSubmit={handleSavePresetSubmit} className="flex gap-1.5">
            <input
              type="text"
              value={presetName}
              onChange={(e) => setPresetName(e.target.value)}
              placeholder="Preset name…"
              className={inputCls}
              autoFocus
            />
            <button
              type="submit"
              className="px-3 py-1.5 text-[12px] font-medium rounded-lg bg-blue-600 text-white hover:bg-blue-700 whitespace-nowrap shrink-0"
            >
              Add
            </button>
          </form>
        )}

        <div className="flex gap-1.5">
          <select
            value={activePreset?.id ?? ''}
            onChange={(e) => setSelectedPresetId(e.target.value)}
            className={selectCls}
            aria-label="Select preset"
          >
            {presets.map((p) => (
              <option key={p.id} value={p.id}>
                {p.name}
              </option>
            ))}
          </select>
          <button
            type="button"
            disabled={!activePreset}
            onClick={() => activePreset && onLoadPreset(activePreset)}
            className="px-3 py-1.5 text-[12px] font-medium rounded-lg border border-neutral-200 dark:border-[#2C313A] bg-neutral-50 dark:bg-[#21252C] text-neutral-800 dark:text-neutral-200 hover:bg-neutral-100 dark:hover:bg-[#2B303A] disabled:opacity-40 whitespace-nowrap shrink-0"
          >
            Load
          </button>
          <button
            type="button"
            disabled={!activePreset}
            onClick={() => activePreset && onDeletePreset(activePreset.id)}
            aria-label="Delete preset"
            className="px-2 py-1.5 rounded-lg border border-neutral-200 dark:border-[#2C313A] text-neutral-500 hover:text-red-500 hover:bg-neutral-100 dark:hover:bg-[#2B303A] disabled:opacity-40 shrink-0"
          >
            <Trash2 className="w-3.5 h-3.5" />
          </button>
        </div>
      </section>

      {/* Paper & Orientation */}
      <section className="space-y-3">
        <h2 className={sectionCls}>Paper &amp; Orientation</h2>

        <div className="space-y-1">
          <label className={labelCls}>Paper size</label>
          <select
            value={settings.paperSizeId}
            onChange={(e) => onChange({ paperSizeId: e.target.value })}
            className={selectCls}
          >
            {PAPER_SIZES.map((p) => (
              <option key={p.id} value={p.id}>
                {p.isCustom ? 'Custom size (mm)' : `${p.label} (${p.widthMm} × ${p.heightMm} mm)`}
              </option>
            ))}
          </select>
        </div>

        {settings.paperSizeId === 'Custom' && (
          <div className="grid grid-cols-2 gap-2">
            <div className="space-y-1">
              <label className={labelCls}>Width (mm)</label>
              <input
                type="number"
                min={25}
                max={1200}
                value={settings.customPaperWidthMm}
                onChange={(e) => onChange({ customPaperWidthMm: Number(e.target.value) })}
                className={inputCls}
              />
            </div>
            <div className="space-y-1">
              <label className={labelCls}>Height (mm)</label>
              <input
                type="number"
                min={25}
                max={1600}
                value={settings.customPaperHeightMm}
                onChange={(e) => onChange({ customPaperHeightMm: Number(e.target.value) })}
                className={inputCls}
              />
            </div>
          </div>
        )}

        <div className="grid grid-cols-2 gap-2">
          <div className="space-y-1">
            <label className={labelCls}>Orientation</label>
            <select
              value={settings.orientation}
              onChange={(e) => onChange({ orientation: e.target.value as OrientationMode })}
              className={selectCls}
            >
              <option value="portrait">Portrait</option>
              <option value="landscape">Landscape</option>
              <option value="auto">Auto detect</option>
            </select>
          </div>
          <div className="space-y-1">
            <label className={labelCls}>Color mode</label>
            <select
              value={settings.colorMode}
              onChange={(e) => onChange({ colorMode: e.target.value as ColorMode })}
              className={selectCls}
            >
              <option value="color">Color</option>
              <option value="grayscale">Grayscale</option>
            </select>
          </div>
        </div>

        <div className="grid grid-cols-2 gap-2">
          <div className="space-y-1">
            <label className={labelCls}>Print quality</label>
            <select
              value={settings.quality}
              onChange={(e) => onChange({ quality: e.target.value as QualityMode })}
              className={selectCls}
            >
              <option value="draft">Draft</option>
              <option value="normal">Normal</option>
              <option value="high">High</option>
              <option value="photo">Photo</option>
            </select>
          </div>
          <div className="space-y-1">
            <label className={labelCls}>Copies</label>
            <input
              type="number"
              min={1}
              max={999}
              value={settings.copies}
              onChange={(e) => onChange({ copies: Math.max(1, Math.min(999, Number(e.target.value) || 1)) })}
              className={inputCls}
            />
          </div>
        </div>
      </section>

      {/* Multi-Image Layout */}
      <section className="space-y-3">
        <h2 className={sectionCls}>Layout &amp; Scaling</h2>

        <div className="space-y-1">
          <label className={labelCls}>Images per page</label>
          <select
            value={settings.layoutMode}
            onChange={(e) => onChange({ layoutMode: e.target.value as LayoutMode })}
            className={selectCls}
          >
            <option value="1">1 image per page</option>
            <option value="2">2 images per page</option>
            <option value="4">4 images per page (2×2)</option>
            <option value="6">6 images per page (2×3)</option>
            <option value="9">9 images per page (3×3)</option>
            <option value="custom">Custom grid…</option>
          </select>
        </div>

        {settings.layoutMode === 'custom' && (
          <div className="grid grid-cols-2 gap-2">
            <div className="space-y-1">
              <label className={labelCls}>Columns</label>
              <input
                type="number"
                min={1}
                max={10}
                value={settings.customColumns}
                onChange={(e) => onChange({ customColumns: Math.max(1, Math.min(10, Number(e.target.value) || 1)) })}
                className={inputCls}
              />
            </div>
            <div className="space-y-1">
              <label className={labelCls}>Rows</label>
              <input
                type="number"
                min={1}
                max={10}
                value={settings.customRows}
                onChange={(e) => onChange({ customRows: Math.max(1, Math.min(10, Number(e.target.value) || 1)) })}
                className={inputCls}
              />
            </div>
          </div>
        )}

        <div className="space-y-1">
          <label className={labelCls}>Scaling mode</label>
          <select
            value={settings.scaleMode}
            onChange={(e) => onChange({ scaleMode: e.target.value as ImageScaleMode })}
            className={selectCls}
          >
            <option value="fit">Fit to page</option>
            <option value="fill">Fill page (crop)</option>
            <option value="original">Original size</option>
            <option value="custom">Custom size (mm)</option>
          </select>
        </div>

        {settings.scaleMode === 'custom' && (
          <div className="grid grid-cols-2 gap-2">
            <div className="space-y-1">
              <label className={labelCls}>Image W (mm)</label>
              <input
                type="number"
                min={5}
                max={1200}
                value={settings.customImageWidthMm}
                onChange={(e) => onChange({ customImageWidthMm: Number(e.target.value) })}
                className={inputCls}
              />
            </div>
            <div className="space-y-1">
              <label className={labelCls}>Image H (mm)</label>
              <input
                type="number"
                min={5}
                max={1200}
                value={settings.customImageHeightMm}
                onChange={(e) => onChange({ customImageHeightMm: Number(e.target.value) })}
                className={inputCls}
              />
            </div>
          </div>
        )}
      </section>

      {/* Margins & Spacing */}
      <section className="space-y-3">
        <h2 className={sectionCls}>Margins &amp; Spacing (mm)</h2>
        <div className="grid grid-cols-4 gap-1.5">
          {([
            ['marginTopMm', 'Top'],
            ['marginBottomMm', 'Bottom'],
            ['marginLeftMm', 'Left'],
            ['marginRightMm', 'Right'],
          ] as const).map(([key, label]) => (
            <div key={key} className="space-y-1">
              <label className="text-[11px] text-neutral-500 dark:text-neutral-400">{label}</label>
              <input
                type="number"
                min={0}
                max={100}
                value={settings[key]}
                onChange={(e) => onChange({ [key]: Math.max(0, Math.min(100, Number(e.target.value) || 0)) })}
                className={inputCls}
              />
            </div>
          ))}
        </div>
        <div className="space-y-1">
          <label className={labelCls}>Spacing between images (mm)</label>
          <input
            type="number"
            min={0}
            max={50}
            value={settings.spacingMm}
            onChange={(e) => onChange({ spacingMm: Math.max(0, Math.min(50, Number(e.target.value) || 0)) })}
            className={inputCls}
          />
        </div>
      </section>

      {/* Finishing Options */}
      <section className="space-y-2">
        <h2 className={sectionCls}>Placement &amp; Finishing</h2>
        <div className="space-y-1.5 pt-1">
          {([
            ['centerImage', 'Center image on page'],
            ['preserveAspectRatio', 'Preserve aspect ratio'],
            ['autoRotateToFit', 'Auto-rotate to fit cell'],
            ['showBorder', 'Border around images'],
            ['showFileName', 'Show filename label'],
            ['showFileDate', 'Show file date'],
            ['showCaption', 'Show image caption'],
            ['showPageNumbers', 'Page numbers on multi-page jobs'],
          ] as const).map(([key, label]) => (
            <label
              key={key}
              className="flex items-center gap-2.5 text-[12.5px] text-neutral-700 dark:text-neutral-300 cursor-pointer select-none py-0.5"
            >
              <input
                type="checkbox"
                checked={settings[key]}
                onChange={(e) => onChange({ [key]: e.target.checked })}
                className="w-3.5 h-3.5 rounded border-neutral-300 dark:border-neutral-600 accent-blue-600"
              />
              <span>{label}</span>
            </label>
          ))}
        </div>

        {selectedImage && (
          <div className="pt-3 space-y-1">
            <label className={labelCls}>Selected image caption</label>
            <input
              type="text"
              value={selectedImage.caption}
              onChange={(e) => onCaptionChange(selectedImage.id, e.target.value)}
              placeholder={`Caption for ${selectedImage.name}`}
              className={inputCls}
            />
          </div>
        )}
      </section>
    </aside>
  );
};

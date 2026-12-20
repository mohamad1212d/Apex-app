import { DEFAULT_PRINT_SETTINGS, PrintPreset, PrintSettings } from '../types/print';

const STORAGE_SETTINGS_KEY = 'apex-print-studio:settings:v1';
const STORAGE_PRESETS_KEY = 'apex-print-studio:presets:v1';
const STORAGE_THEME_KEY = 'apex-print-studio:theme:v1';

const DEFAULT_PRESETS: PrintPreset[] = [
  {
    id: 'preset-a4-photo',
    name: 'A4 Full Photo',
    createdAt: '2026-01-01',
    settings: {
      ...DEFAULT_PRINT_SETTINGS,
      paperSizeId: 'A4',
      orientation: 'auto',
      scaleMode: 'fit',
      layoutMode: '1',
      marginTopMm: 8,
      marginBottomMm: 8,
      marginLeftMm: 8,
      marginRightMm: 8,
      quality: 'photo',
      centerImage: true,
      preserveAspectRatio: true,
    },
  },
  {
    id: 'preset-contact-9',
    name: 'Contact Sheet (9-Up)',
    createdAt: '2026-01-01',
    settings: {
      ...DEFAULT_PRINT_SETTINGS,
      paperSizeId: 'A4',
      orientation: 'portrait',
      scaleMode: 'fit',
      layoutMode: '9',
      spacingMm: 4,
      marginTopMm: 10,
      marginBottomMm: 12,
      marginLeftMm: 10,
      marginRightMm: 10,
      showFileName: true,
      showPageNumbers: true,
      showBorder: true,
    },
  },
];

export function loadSavedSettings(): PrintSettings {
  try {
    const raw = localStorage.getItem(STORAGE_SETTINGS_KEY);
    if (!raw) return { ...DEFAULT_PRINT_SETTINGS };
    return { ...DEFAULT_PRINT_SETTINGS, ...JSON.parse(raw) };
  } catch {
    return { ...DEFAULT_PRINT_SETTINGS };
  }
}

export function saveSettings(settings: PrintSettings): void {
  try {
    localStorage.setItem(STORAGE_SETTINGS_KEY, JSON.stringify(settings));
  } catch {
    // Ignore storage quota errors
  }
}

export function loadSavedPresets(): PrintPreset[] {
  try {
    const raw = localStorage.getItem(STORAGE_PRESETS_KEY);
    if (!raw) return DEFAULT_PRESETS;
    const parsed = JSON.parse(raw);
    return Array.isArray(parsed) ? parsed : DEFAULT_PRESETS;
  } catch {
    return DEFAULT_PRESETS;
  }
}

export function savePresets(presets: PrintPreset[]): void {
  try {
    localStorage.setItem(STORAGE_PRESETS_KEY, JSON.stringify(presets));
  } catch {
    // Ignore storage quota errors
  }
}

export function loadSavedTheme(): 'dark' | 'light' {
  try {
    return localStorage.getItem(STORAGE_THEME_KEY) === 'light' ? 'light' : 'dark';
  } catch {
    return 'dark';
  }
}

export function saveTheme(theme: 'dark' | 'light'): void {
  try {
    localStorage.setItem(STORAGE_THEME_KEY, theme);
  } catch {
    // Ignore storage quota errors
  }
}

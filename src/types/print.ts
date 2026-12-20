export type ImageScaleMode = 'fit' | 'fill' | 'original' | 'custom';
export type LayoutMode = '1' | '2' | '4' | '6' | '9' | 'custom';
export type OrientationMode = 'portrait' | 'landscape' | 'auto';
export type ColorMode = 'color' | 'grayscale';
export type QualityMode = 'draft' | 'normal' | 'high' | 'photo';
export type AppTab = 'studio' | 'source' | 'guide';
export type ViewportMode = 'preview' | 'inspector';

export interface PaperSizeDef {
  id: string;
  label: string;
  widthMm: number;
  heightMm: number;
  isCustom?: boolean;
}

export const PAPER_SIZES: PaperSizeDef[] = [
  { id: 'A4', label: 'A4', widthMm: 210, heightMm: 297 },
  { id: 'A3', label: 'A3', widthMm: 297, heightMm: 420 },
  { id: 'A5', label: 'A5', widthMm: 148, heightMm: 210 },
  { id: 'Letter', label: 'Letter', widthMm: 215.9, heightMm: 279.4 },
  { id: 'Legal', label: 'Legal', widthMm: 215.9, heightMm: 355.6 },
  { id: 'Custom', label: 'Custom', widthMm: 210, heightMm: 297, isCustom: true },
];

export interface ImageItem {
  id: string;
  name: string;
  url: string;
  fileSizeBytes: number;
  fileDate: string;
  width: number;
  height: number;
  rotation: number; // 0, 90, 180, 270
  caption: string;
  mimeType: string;
}

export interface PrintSettings {
  paperSizeId: string;
  customPaperWidthMm: number;
  customPaperHeightMm: number;
  orientation: OrientationMode;
  colorMode: ColorMode;
  quality: QualityMode;
  copies: number;
  marginTopMm: number;
  marginBottomMm: number;
  marginLeftMm: number;
  marginRightMm: number;
  scaleMode: ImageScaleMode;
  customImageWidthMm: number;
  customImageHeightMm: number;
  centerImage: boolean;
  preserveAspectRatio: boolean;
  layoutMode: LayoutMode;
  customColumns: number;
  customRows: number;
  spacingMm: number;
  showBorder: boolean;
  borderThicknessPt: number;
  showCaption: boolean;
  showFileName: boolean;
  showFileDate: boolean;
  showPageNumbers: boolean;
  autoRotateToFit: boolean;
}

export const DEFAULT_PRINT_SETTINGS: PrintSettings = {
  paperSizeId: 'A4',
  customPaperWidthMm: 210,
  customPaperHeightMm: 297,
  orientation: 'portrait',
  colorMode: 'color',
  quality: 'high',
  copies: 1,
  marginTopMm: 10,
  marginBottomMm: 10,
  marginLeftMm: 10,
  marginRightMm: 10,
  scaleMode: 'fit',
  customImageWidthMm: 150,
  customImageHeightMm: 100,
  centerImage: true,
  preserveAspectRatio: true,
  layoutMode: '1',
  customColumns: 2,
  customRows: 2,
  spacingMm: 6,
  showBorder: false,
  borderThicknessPt: 1,
  showCaption: false,
  showFileName: false,
  showFileDate: false,
  showPageNumbers: false,
  autoRotateToFit: true,
};

export interface PrintPreset {
  id: string;
  name: string;
  createdAt: string;
  settings: PrintSettings;
}

export interface RectMm {
  x: number;
  y: number;
  width: number;
  height: number;
}

export interface PlacementMm {
  image: ImageItem;
  cellRect: RectMm;
  clipRect: RectMm;
  drawRect: RectMm;
  totalRotation: number;
  shouldClip: boolean;
  labelText: string | null;
  labelRect: RectMm | null;
}

export interface PageLayoutMm {
  pageIndex: number;
  totalPages: number;
  pageWidthMm: number;
  pageHeightMm: number;
  isLandscape: boolean;
  contentRect: RectMm;
  footerRect: RectMm;
  placements: PlacementMm[];
  pageNumberText: string | null;
}

export interface SolutionTreeNode {
  name: string;
  path: string;
  type: 'file' | 'directory';
  size?: number;
  language?: string;
  children?: SolutionTreeNode[];
}

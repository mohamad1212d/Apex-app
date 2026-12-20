import { ImageItem, PageLayoutMm, PAPER_SIZES, PlacementMm, PrintSettings, RectMm } from '../types/print';

export function resolveGrid(settings: PrintSettings): { cols: number; rows: number } {
  switch (settings.layoutMode) {
    case '1':
      return { cols: 1, rows: 1 };
    case '2':
      return { cols: 1, rows: 2 };
    case '4':
      return { cols: 2, rows: 2 };
    case '6':
      return { cols: 2, rows: 3 };
    case '9':
      return { cols: 3, rows: 3 };
    case 'custom':
      return {
        cols: Math.min(10, Math.max(1, Math.round(settings.customColumns || 1))),
        rows: Math.min(10, Math.max(1, Math.round(settings.customRows || 1))),
      };
  }
}

export function resolvePaperMm(settings: PrintSettings): { widthMm: number; heightMm: number } {
  if (settings.paperSizeId === 'Custom') {
    return {
      widthMm: Math.max(25, settings.customPaperWidthMm || 210),
      heightMm: Math.max(25, settings.customPaperHeightMm || 297),
    };
  }
  const match = PAPER_SIZES.find((p) => p.id === settings.paperSizeId) ?? PAPER_SIZES[0];
  return { widthMm: match.widthMm, heightMm: match.heightMm };
}

function getEffectiveSize(item: ImageItem, rotation: number): { w: number; h: number } {
  const norm = ((rotation % 360) + 360) % 360;
  const swap = norm % 180 !== 0;
  return {
    w: Math.max(1, swap ? item.height : item.width),
    h: Math.max(1, swap ? item.width : item.height),
  };
}

function calculateDrawRect(
  imgW: number,
  imgH: number,
  area: RectMm,
  settings: PrintSettings
): RectMm {
  let targetW = area.width;
  let targetH = area.height;

  if (settings.scaleMode === 'fit') {
    if (settings.preserveAspectRatio) {
      const scale = Math.min(area.width / imgW, area.height / imgH);
      targetW = imgW * scale;
      targetH = imgH * scale;
    }
  } else if (settings.scaleMode === 'fill') {
    if (settings.preserveAspectRatio) {
      const scale = Math.max(area.width / imgW, area.height / imgH);
      targetW = imgW * scale;
      targetH = imgH * scale;
    }
  } else if (settings.scaleMode === 'original') {
    // Standard 96 DPI display baseline converted to physical mm (25.4 mm/in)
    targetW = (imgW / 96) * 25.4;
    targetH = (imgH / 96) * 25.4;
  } else if (settings.scaleMode === 'custom') {
    const reqW = Math.max(5, settings.customImageWidthMm || 100);
    const reqH = Math.max(5, settings.customImageHeightMm || 100);
    if (settings.preserveAspectRatio) {
      const scale = Math.min(reqW / imgW, reqH / imgH);
      targetW = imgW * scale;
      targetH = imgH * scale;
    } else {
      targetW = reqW;
      targetH = reqH;
    }
  }

  const x = settings.centerImage ? area.x + (area.width - targetW) / 2 : area.x;
  const y = settings.centerImage ? area.y + (area.height - targetH) / 2 : area.y;

  return {
    x,
    y,
    width: Math.max(1, targetW),
    height: Math.max(1, targetH),
  };
}

function buildLabelText(item: ImageItem, settings: PrintSettings): string | null {
  const parts: string[] = [];
  if (settings.showCaption && item.caption.trim()) parts.push(item.caption.trim());
  if (settings.showFileName) parts.push(item.name);
  if (settings.showFileDate) parts.push(item.fileDate);
  return parts.length > 0 ? parts.join(' · ') : null;
}

export function buildPrintPages(images: ImageItem[], settings: PrintSettings): PageLayoutMm[] {
  if (images.length === 0) return [];

  const { widthMm: baseW, heightMm: baseH } = resolvePaperMm(settings);
  const { cols, rows } = resolveGrid(settings);
  const perPage = Math.max(1, cols * rows);
  const totalPages = Math.ceil(images.length / perPage);

  const footerMm = settings.showPageNumbers ? 8 : 0;
  const labelMm = settings.showCaption || settings.showFileName || settings.showFileDate ? 6.5 : 0;
  const pages: PageLayoutMm[] = [];

  for (let pageIdx = 0; pageIdx < totalPages; pageIdx++) {
    const pageImages = images.slice(pageIdx * perPage, (pageIdx + 1) * perPage);

    let isLandscape = false;
    if (settings.orientation === 'landscape') {
      isLandscape = true;
    } else if (settings.orientation === 'auto') {
      if (pageImages.length === 1) {
        const eff = getEffectiveSize(pageImages[0], pageImages[0].rotation);
        isLandscape = eff.w >= eff.h;
      } else {
        const landscapeCount = pageImages.filter((i) => {
          const eff = getEffectiveSize(i, i.rotation);
          return eff.w >= eff.h;
        }).length;
        const mostlyLandscape = landscapeCount > pageImages.length / 2;
        isLandscape = cols > rows ? !mostlyLandscape : mostlyLandscape;
      }
    }

    const pageWidthMm = isLandscape ? Math.max(baseW, baseH) : Math.min(baseW, baseH);
    const pageHeightMm = isLandscape ? Math.min(baseW, baseH) : Math.max(baseW, baseH);

    const mTop = Math.max(0, Math.min(100, settings.marginTopMm));
    const mBottom = Math.max(0, Math.min(100, settings.marginBottomMm));
    const mLeft = Math.max(0, Math.min(100, settings.marginLeftMm));
    const mRight = Math.max(0, Math.min(100, settings.marginRightMm));
    const spacing = Math.max(0, Math.min(50, settings.spacingMm));

    const contentWidth = Math.max(10, pageWidthMm - mLeft - mRight);
    const contentHeight = Math.max(10, pageHeightMm - mTop - mBottom - footerMm);

    const contentRect: RectMm = { x: mLeft, y: mTop, width: contentWidth, height: contentHeight };
    const footerRect: RectMm = { x: mLeft, y: pageHeightMm - mBottom - footerMm, width: contentWidth, height: footerMm };

    let effCols = cols;
    let effRows = rows;
    if (isLandscape && rows > cols) {
      effCols = rows;
      effRows = cols;
    }

    const cellW = Math.max(5, (contentWidth - spacing * (effCols - 1)) / effCols);
    const cellH = Math.max(5, (contentHeight - spacing * (effRows - 1)) / effRows);

    const placements: PlacementMm[] = pageImages.map((item, idx) => {
      const r = Math.floor(idx / effCols);
      const c = idx % effCols;
      const cellX = contentRect.x + c * (cellW + spacing);
      const cellY = contentRect.y + r * (cellH + spacing);
      const cellRect: RectMm = { x: cellX, y: cellY, width: cellW, height: cellH };

      const availableH = Math.max(4, cellH - labelMm);
      const clipRect: RectMm = { x: cellX, y: cellY, width: cellW, height: availableH };

      let extraAutoRotate = 0;
      const baseEff = getEffectiveSize(item, item.rotation);
      const isItemLandscape = baseEff.w >= baseEff.h;
      if (settings.autoRotateToFit && settings.orientation !== 'auto' && perPage > 1) {
        const cellLandscape = clipRect.width > clipRect.height * 1.05;
        const cellPortrait = clipRect.height > clipRect.width * 1.05;
        if ((cellLandscape && !isItemLandscape) || (cellPortrait && isItemLandscape)) {
          extraAutoRotate = 90;
        }
      }

      const totalRotation = (((item.rotation + extraAutoRotate) % 360) + 360) % 360;
      const eff = getEffectiveSize(item, totalRotation);
      const drawRect = calculateDrawRect(eff.w, eff.h, clipRect, settings);
      const shouldClip = settings.scaleMode === 'fill' || settings.scaleMode === 'original';

      const labelText = buildLabelText(item, settings);
      const labelRect = labelText
        ? { x: cellX, y: cellY + availableH + 0.6, width: cellW, height: Math.max(3, labelMm - 0.6) }
        : null;

      return {
        image: item,
        cellRect,
        clipRect,
        drawRect,
        totalRotation,
        shouldClip,
        labelText,
        labelRect,
      };
    });

    pages.push({
      pageIndex: pageIdx,
      totalPages,
      pageWidthMm,
      pageHeightMm,
      isLandscape,
      contentRect,
      footerRect,
      placements,
      pageNumberText: settings.showPageNumbers ? `Page ${pageIdx + 1} of ${totalPages}` : null,
    });
  }

  return pages;
}

export function formatAspectRatio(width: number, height: number): string {
  if (width <= 0 || height <= 0) return '—';
  const gcd = (a: number, b: number): number => (b === 0 ? a : gcd(b, a % b));
  const d = gcd(Math.round(width), Math.round(height));
  const rw = Math.round(width) / d;
  const rh = Math.round(height) / d;
  if (rw > 30 || rh > 30) {
    return `${(width / height).toFixed(2)}:1`;
  }
  return `${rw}:${rh}`;
}

export function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

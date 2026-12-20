import React from 'react';
import { PageLayoutMm, PrintSettings } from '../types/print';

interface PrintPreviewSheetProps {
  page: PageLayoutMm;
  settings: PrintSettings;
  scalePxPerMm?: number;
  forPrint?: boolean;
}

export const PrintPreviewSheet: React.FC<PrintPreviewSheetProps> = ({
  page,
  settings,
  scalePxPerMm = 2.2,
  forPrint = false,
}) => {
  const toUnit = (mm: number) => (forPrint ? `${mm}mm` : `${mm * scalePxPerMm}px`);
  const isGrayscale = settings.colorMode === 'grayscale';
  const borderWidth = forPrint
    ? `${settings.borderThicknessPt}pt`
    : `${Math.max(0.75, settings.borderThicknessPt * (scalePxPerMm / 2.83))}px`;

  return (
    <div
      className={
        forPrint
          ? 'print-sheet'
          : 'relative bg-white shadow-[0_18px_48px_rgba(0,0,0,0.42)] ring-1 ring-black/10 dark:ring-white/10 transition-transform duration-200 ease-out'
      }
      style={{
        width: toUnit(page.pageWidthMm),
        height: toUnit(page.pageHeightMm),
        position: 'relative',
        overflow: 'hidden',
        backgroundColor: '#FFFFFF',
      }}
    >
      {/* Subtle non-printing margin guide */}
      {!forPrint && (
        <div
          aria-hidden="true"
          className="pointer-events-none absolute border border-dashed border-blue-500/35"
          style={{
            left: toUnit(page.contentRect.x),
            top: toUnit(page.contentRect.y),
            width: toUnit(page.contentRect.width),
            height: toUnit(page.contentRect.height),
          }}
        />
      )}

      {page.placements.map((placement, idx) => {
        const swapAxes = placement.totalRotation % 180 !== 0;
        const innerW = swapAxes ? placement.drawRect.height : placement.drawRect.width;
        const innerH = swapAxes ? placement.drawRect.width : placement.drawRect.height;

        const offsetLeft = placement.drawRect.x - placement.clipRect.x + (placement.drawRect.width - innerW) / 2;
        const offsetTop = placement.drawRect.y - placement.clipRect.y + (placement.drawRect.height - innerH) / 2;

        return (
          <React.Fragment key={`${placement.image.id}-${idx}`}>
            <div
              style={{
                position: 'absolute',
                left: toUnit(placement.clipRect.x),
                top: toUnit(placement.clipRect.y),
                width: toUnit(placement.clipRect.width),
                height: toUnit(placement.clipRect.height),
                overflow: placement.shouldClip ? 'hidden' : 'visible',
              }}
            >
              <img
                src={placement.image.url}
                alt={placement.image.name}
                referrerPolicy="no-referrer"
                draggable={false}
                style={{
                  position: 'absolute',
                  left: toUnit(offsetLeft),
                  top: toUnit(offsetTop),
                  width: toUnit(innerW),
                  height: toUnit(innerH),
                  maxWidth: 'none',
                  maxHeight: 'none',
                  objectFit: 'fill',
                  transform: `rotate(${placement.totalRotation}deg)`,
                  transformOrigin: 'center center',
                  filter: isGrayscale ? 'grayscale(100%)' : undefined,
                }}
              />

              {settings.showBorder && (
                <div
                  aria-hidden="true"
                  style={{
                    position: 'absolute',
                    left: placement.shouldClip ? 0 : toUnit(placement.drawRect.x - placement.clipRect.x),
                    top: placement.shouldClip ? 0 : toUnit(placement.drawRect.y - placement.clipRect.y),
                    width: placement.shouldClip ? toUnit(placement.clipRect.width) : toUnit(placement.drawRect.width),
                    height: placement.shouldClip ? toUnit(placement.clipRect.height) : toUnit(placement.drawRect.height),
                    border: `${borderWidth} solid #CBD5E1`,
                    boxSizing: 'border-box',
                    pointerEvents: 'none',
                  }}
                />
              )}
            </div>

            {placement.labelText && placement.labelRect && (
              <div
                style={{
                  position: 'absolute',
                  left: toUnit(placement.labelRect.x),
                  top: toUnit(placement.labelRect.y),
                  width: toUnit(placement.labelRect.width),
                  height: toUnit(placement.labelRect.height),
                  fontSize: forPrint ? '8.5pt' : `${Math.max(7, scalePxPerMm * 3.0)}px`,
                  lineHeight: 1.2,
                  color: '#334155',
                  textAlign: 'center',
                  whiteSpace: 'nowrap',
                  overflow: 'hidden',
                  textOverflow: 'ellipsis',
                  fontFamily: '"Segoe UI", "Plus Jakarta Sans", sans-serif',
                }}
              >
                {placement.labelText}
              </div>
            )}
          </React.Fragment>
        );
      })}

      {page.pageNumberText && (
        <div
          style={{
            position: 'absolute',
            left: toUnit(page.footerRect.x),
            top: toUnit(page.footerRect.y + 1.5),
            width: toUnit(page.footerRect.width),
            fontSize: forPrint ? '8.5pt' : `${Math.max(7.5, scalePxPerMm * 3.1)}px`,
            color: '#475569',
            textAlign: 'center',
            fontFamily: '"Segoe UI", "Plus Jakarta Sans", sans-serif',
          }}
        >
          {page.pageNumberText}
        </div>
      )}
    </div>
  );
};

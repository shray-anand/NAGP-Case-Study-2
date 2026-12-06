// tp-trend-chart's legend (specs/006 FR-027): each series' colour with its marker shape and label,
// and the hatch for withheld points when any are shown.
import { h, type FunctionalComponent } from '@stencil/core';
import { HATCH_ROTATION, LEGEND_HATCH, LEGEND_HATCH_ID, SWATCH } from './constants';
import { shapeFor, shapePath } from './paths';
import type { LegendProps } from './types';

/** The legend list. */
export const Legend: FunctionalComponent<LegendProps> = ({ series, kind, withheldText }) => {
  const viewBox = `0 0 ${SWATCH.width} ${SWATCH.height}`;
  const middle = SWATCH.height / 2;
  return (
    <ul part="legend" class="legend">
      {series.map((item) => {
        const shape = shapeFor(item.colorIndex);
        return (
          <li class="legend-item" data-series={item.id}>
            <svg class={`swatch series-${item.colorIndex}`} viewBox={viewBox} aria-hidden="true">
              {kind === 'line' ? (
                <line class="line" x1="0" y1={middle} x2={SWATCH.width} y2={middle} />
              ) : (
                <rect class="column" x={SWATCH.columnInset} y="0" width={SWATCH.columnWidth} height={SWATCH.height} />
              )}
              {kind === 'line' ? (
                <path class={`marker ${shape}`} d={shapePath(shape, SWATCH.width / 2, middle)} />
              ) : null}
            </svg>
            <span class="label">{item.label}</span>
          </li>
        );
      })}
      {withheldText === null ? null : (
        <li class="legend-item withheld-entry">
          <svg class="swatch" viewBox={viewBox} aria-hidden="true">
            <defs>
              <pattern
                id={LEGEND_HATCH_ID}
                width={LEGEND_HATCH.tile}
                height={LEGEND_HATCH.tile}
                patternUnits="userSpaceOnUse"
                patternTransform={HATCH_ROTATION}
              >
                <rect class="hatch" width={LEGEND_HATCH.stripe} height={LEGEND_HATCH.tile} />
              </pattern>
            </defs>
            <rect
              class="withheld"
              x="0"
              y="0"
              width={SWATCH.width}
              height={SWATCH.height}
              fill={`url(#${LEGEND_HATCH_ID})`}
            />
          </svg>
          <span class="label">{withheldText}</span>
        </li>
      )}
    </ul>
  );
};

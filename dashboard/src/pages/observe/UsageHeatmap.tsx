import { useTranslation } from 'react-i18next';
import type { UsageHeatmap as Heatmap, UsageHeatmapLayout } from '../../api';
import { useLocale } from '../../i18n/runtime';
import { formatNumber } from '../../lib/format';
import { quartiles, shadeOf } from './usageModel';

interface Layout extends UsageHeatmapLayout {
  utcOffsetMinutes?: number;
  columnTimesUnixMs?: number[];
  rowTimesUnixMs?: number[];
}

/** Format an instant as wall time at the layout's fixed offset (UTC getters on a shifted date). */
function wall(locale: string, ms: number, lay: Layout, opts: Intl.DateTimeFormatOptions): string {
  const shifted = new Date(ms + (lay.utcOffsetMinutes ?? 0) * 60_000);
  try {
    return new Intl.DateTimeFormat(locale, { ...opts, timeZone: 'UTC' }).format(shifted);
  } catch {
    return shifted.toISOString().slice(0, 16).replace('T', ' ');
  }
}

const TIME: Intl.DateTimeFormatOptions = { hour: '2-digit', minute: '2-digit', hourCycle: 'h23' };
const MONTH_DAY: Intl.DateTimeFormatOptions = { month: 'numeric', day: 'numeric' };

/** A column's label, localized from the instant it describes; numeric kinds use the server's label. */
function columnLabel(locale: string, lay: Layout, c: number): string {
  const ms = lay.columnTimesUnixMs?.[c];
  const fallback = lay.columnLabels?.[c] ?? '';
  if (ms === undefined) return fallback;
  switch (lay.columnKind) {
    case 'weekdate':
      return wall(locale, ms, lay, { weekday: 'short' }) + ' ' + wall(locale, ms, lay, MONTH_DAY);
    case 'halfday':
      return wall(locale, ms, lay, { weekday: 'short' });
    case 'date':
      return wall(locale, ms, lay, MONTH_DAY);
    case 'month':
      return wall(locale, ms, lay, { month: 'short' });
    case 'datetime':
      return wall(locale, ms, lay, MONTH_DAY) + ' ' + wall(locale, ms, lay, TIME);
    case 'fulldate':
      return wall(locale, ms, lay, { year: 'numeric', month: 'short', day: 'numeric' });
    default:
      return fallback;
  }
}

function rowLabel(locale: string, lay: Layout, r: number): string {
  const ms = lay.rowTimesUnixMs?.[r];
  if (ms !== undefined && lay.rowKind === 'weekday') return wall(locale, ms, lay, { weekday: 'short' });
  if (ms !== undefined && lay.rowKind === 'week')
    return wall(locale, ms, lay, { year: 'numeric', month: 'short', day: 'numeric' });
  return lay.rowLabels?.[r] ?? '';
}

/** Total tokens per time cell, shaded by quartile; a cell opens its calls in the events table. */
export function UsageHeatmap({
  data,
  onSelect,
}: {
  data: Heatmap;
  onSelect: (startMs: number, widthMs: number) => void;
}) {
  const { t } = useTranslation();
  const locale = useLocale();
  const lay = data.layout as Layout;
  const rows = lay.rows;
  const columns = lay.columns;
  const tokens = data.totalTokens ?? [];
  const calls = data.calls ?? [];
  const thresholds = quartiles(tokens);
  const starts = lay.cellStartsUnixMs ?? [];
  const outside = lay.outsideWindow ?? [];
  const labelEvery = Math.max(1, Math.ceil(columns / 12));
  const cellWindow = (start: number) =>
    wall(locale, start, lay, { month: 'short', day: 'numeric' }) +
    ' ' +
    wall(locale, start, lay, TIME) +
    ' - ' +
    wall(locale, start + lay.bucketMs, lay, TIME);

  return (
    <div className="usage-heatmap-wrap">
      <div
        className="usage-heatmap"
        role="grid"
        aria-label={t('usage.tabHeatmap')}
        style={{ gridTemplateColumns: 'max-content repeat(' + columns + ', minmax(10px, 1fr))' }}
      >
        <div className="hm-corner" />
        {Array.from({ length: columns }, (_, c) => (
          <div key={'x' + c} className="hm-x" role="columnheader">
            {c % labelEvery === 0 ? columnLabel(locale, lay, c) : ''}
          </div>
        ))}
        {Array.from({ length: rows }, (_, r) => (
          <div key={'r' + r} role="row" style={{ display: 'contents' }}>
            <div className="hm-y" role="rowheader">
              {rowLabel(locale, lay, r)}
            </div>
            {Array.from({ length: columns }, (_, c) => {
              const i = r * columns + c;
              const start = starts[i];
              if (start === undefined || outside[i])
                return <div key={i} className="hm-cell hm-future" role="gridcell" />;
              const level = shadeOf(tokens[i] ?? 0, thresholds);
              const label = t('usage.heatmapCell', {
                window: cellWindow(start),
                tokens: formatNumber(locale, tokens[i] ?? 0),
                calls: formatNumber(locale, calls[i] ?? 0),
              });
              return (
                <button
                  key={i}
                  type="button"
                  role="gridcell"
                  className={'hm-cell hm-' + level}
                  title={label}
                  aria-label={label}
                  disabled={!(calls[i] ?? 0)}
                  onClick={() => onSelect(start, lay.bucketMs)}
                />
              );
            })}
          </div>
        ))}
      </div>
      <div className="chart-legend">
        <span>{t('usage.heatmapLess')}</span>
        {[0, 1, 2, 3, 4].map((level) => (
          <span key={level} className={'swatch hm-' + level} />
        ))}
        <span>{t('usage.heatmapMore')}</span>
        <span>{t('usage.heatmapHint')}</span>
      </div>
    </div>
  );
}

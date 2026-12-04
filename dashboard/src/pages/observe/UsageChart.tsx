import { useEffect, useRef, useState, type KeyboardEvent, type RefObject } from 'react';
import { createPortal } from 'react-dom';
import { useTranslation } from 'react-i18next';
import { useLocale } from '../../i18n/runtime';
import { niceTicks } from '../../lib/activityRange';
import { formatDate, formatDateTime, formatDuration, formatNumber, formatTime } from '../../lib/format';
import { chartMax, type ChartModel, type ChartPoint, type SeriesDef, type UsageRange } from './usageModel';

const PAD = { top: 12, right: 10, bottom: 28, left: 56 };

function useWidth<T extends HTMLElement>(fallback: number): [RefObject<T | null>, number] {
  const ref = useRef<T>(null);
  const [width, setWidth] = useState(fallback);
  useEffect(() => {
    const el = ref.current;
    if (!el) return;
    const update = () => setWidth(Math.max(240, Math.round(el.getBoundingClientRect().width)));
    update();
    if (typeof ResizeObserver === 'undefined') return;
    const observer = new ResizeObserver(update);
    observer.observe(el);
    return () => observer.disconnect();
  }, []);
  return [ref, width];
}

/** A chart value in its unit: a count, tokens (compact), US dollars, a duration, or tokens per second. */
export function useValueFormat(): (format: ChartModel['format'], value: number, compact?: boolean) => string {
  const { t } = useTranslation();
  const locale = useLocale();
  return (format, value, compact) => {
    switch (format) {
      case 'usd':
        return formatNumber(locale, value, {
          style: 'currency',
          currency: 'USD',
          maximumFractionDigits: value < 1 ? 4 : 2,
        });
      case 'ms':
        return formatDuration(locale, value);
      case 'rate':
        return t('usage.tokensPerSecond', { value: formatNumber(locale, value, { maximumFractionDigits: 0 }) });
      default:
        return formatNumber(locale, value, compact || format === 'tokens' ? { notation: 'compact' } : undefined);
    }
  };
}

/**
 * The usage chart: stacked bars (calls, tokens, cost, a split dimension) or distributions (latency, time to first
 * token, streaming, throughput) drawn as a min-max wick, an average-p95 box, and an average line. A column is
 * selectable with the mouse or the keyboard (Left, Right, Enter) to list its calls below.
 */
export function UsageChart({
  model,
  range,
  ariaLabel,
  onSelect,
  height = 260,
}: {
  model: ChartModel;
  range: UsageRange;
  ariaLabel: string;
  onSelect?: (point: ChartPoint) => void;
  height?: number;
}) {
  const { t } = useTranslation();
  const locale = useLocale();
  const fmt = useValueFormat();
  const [box, W] = useWidth<HTMLDivElement>(760);
  const H = W < 560 ? Math.min(height, 220) : height;
  const [hover, setHover] = useState<{ index: number; x: number; y: number } | null>(null);
  const [focus, setFocus] = useState(-1);
  const points = model.points;
  const ticks = niceTicks(chartMax(model), 3);
  const top = ticks[ticks.length - 1] || 1;
  const plotW = W - PAD.left - PAD.right;
  const plotH = H - PAD.top - PAD.bottom;
  const barW = plotW / Math.max(1, points.length);
  const y = (v: number) => PAD.top + plotH - (Math.min(v, top) / top) * plotH;
  const labelEvery = Math.max(1, Math.ceil(points.length / Math.max(2, Math.floor(plotW / 84))));
  const short = range === 'hour' || range === 'day';
  const axisLabel = (ms: number) => (short ? formatTime(locale, ms) : formatDate(locale, ms));
  const name = (s: SeriesDef) => (s.literal ? s.label : t(s.label));

  const onKey = (e: KeyboardEvent<SVGSVGElement>) => {
    if (!points.length) return;
    if (e.key === 'ArrowRight' || e.key === 'ArrowLeft') {
      e.preventDefault();
      const next = Math.max(
        0,
        Math.min(points.length - 1, (focus < 0 ? 0 : focus) + (e.key === 'ArrowRight' ? 1 : -1)),
      );
      setFocus(next);
    } else if ((e.key === 'Enter' || e.key === ' ') && focus >= 0) {
      e.preventDefault();
      onSelect?.(points[focus]);
    }
  };

  const tip = hover ? points[hover.index] : focus >= 0 ? points[focus] : null;
  const tipPos = hover ?? null;

  return (
    <div className="activity-chart usage-chart" ref={box}>
      <svg
        width={W}
        height={H}
        viewBox={`0 0 ${W} ${H}`}
        role="img"
        aria-label={t('usage.chartAria', { chart: ariaLabel })}
        tabIndex={0}
        onKeyDown={onKey}
        onBlur={() => setFocus(-1)}
      >
        {ticks.map((tick) => (
          <g key={tick}>
            <line className="grid" x1={PAD.left} x2={W - PAD.right} y1={y(tick)} y2={y(tick)} strokeDasharray="2 3" />
            <text className="axis" x={PAD.left - 6} y={y(tick) + 3} textAnchor="end">
              {fmt(model.format, tick, true)}
            </text>
          </g>
        ))}
        {points.map((p, i) => {
          const x = PAD.left + i * barW;
          const inner = Math.max(1, barW * 0.76);
          const left = x + (barW - inner) / 2;
          let stacked = 0;
          return (
            <g
              key={p.startMs + ':' + i}
              onMouseMove={(e) => setHover({ index: i, x: e.clientX, y: e.clientY })}
              onMouseLeave={() => setHover(null)}
              onClick={() => onSelect?.(p)}
            >
              <rect
                className="bar"
                x={x}
                y={PAD.top}
                width={barW}
                height={plotH}
                fill={focus === i ? 'var(--color-accent-soft)' : 'transparent'}
              />
              {model.kind === 'dist' && p.dist && p.dist.count > 0 ? (
                <>
                  <line
                    x1={x + barW / 2}
                    x2={x + barW / 2}
                    y1={y(p.dist.max)}
                    y2={y(p.dist.min)}
                    stroke={model.series[0].color}
                    strokeWidth={1}
                  />
                  <rect
                    x={left}
                    y={y(Math.max(p.dist.p95, p.dist.avg))}
                    width={inner}
                    height={Math.max(1, y(p.dist.avg) - y(Math.max(p.dist.p95, p.dist.avg)))}
                    fill={model.series[0].color}
                    opacity={0.55}
                  />
                  <line
                    x1={left}
                    x2={left + inner}
                    y1={y(p.dist.avg)}
                    y2={y(p.dist.avg)}
                    stroke={model.series[0].color}
                    strokeWidth={2}
                  />
                </>
              ) : null}
              {model.kind === 'stack'
                ? p.values.map((v, si) => {
                    if (v <= 0) return null;
                    const y0 = y(stacked);
                    stacked += v;
                    return (
                      <rect
                        key={si}
                        x={left}
                        y={y(stacked)}
                        width={inner}
                        height={Math.max(0.5, y0 - y(stacked))}
                        fill={model.series[si]?.color}
                      />
                    );
                  })
                : null}
              {i % labelEvery === 0 ? (
                <text className="axis" x={x + barW / 2} y={H - 8} textAnchor="middle">
                  {axisLabel(p.startMs)}
                </text>
              ) : null}
            </g>
          );
        })}
      </svg>
      <div className="chart-legend">
        {model.series.map((s) => (
          <span key={s.csv + s.label}>
            <span className="swatch" style={{ background: s.color }} />
            {name(s)}
          </span>
        ))}
        {onSelect ? <span>{t('usage.drillHint')}</span> : null}
      </div>
      {tip && tipPos
        ? createPortal(
            <div
              className="tooltip"
              style={{ top: tipPos.y + 14, left: Math.min(tipPos.x + 14, window.innerWidth - 270) }}
            >
              <div className="small muted">{formatDateTime(locale, tip.startMs)}</div>
              {model.kind === 'dist' && tip.dist ? (
                <>
                  <div>{t('usage.distLine', { name: t('usage.avg'), value: fmt(model.format, tip.dist.avg) })}</div>
                  <div>{t('usage.distLine', { name: 'p95', value: fmt(model.format, tip.dist.p95) })}</div>
                  <div>{t('usage.distLine', { name: 'p99', value: fmt(model.format, tip.dist.p99) })}</div>
                  <div>{t('usage.distLine', { name: t('usage.max'), value: fmt(model.format, tip.dist.max) })}</div>
                  <div>{t('usage.calls', { count: tip.dist.count })}</div>
                </>
              ) : (
                model.series.map((s, si) => (
                  <div key={s.csv + si}>
                    {t('usage.distLine', { name: name(s), value: fmt(model.format, tip.values[si] ?? 0) })}
                  </div>
                ))
              )}
            </div>,
            document.body,
          )
        : null}
    </div>
  );
}

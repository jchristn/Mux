import { useTranslation } from 'react-i18next';
import type { UsageBreakdownRow, UsageDistribution, UsageErrorCount, UsageSummary } from '../../api';
import { DataTable, EmptyState, type Column } from '../../components/DataTable';
import { Kpi } from '../../components/Kpi';
import { useLocale } from '../../i18n/runtime';
import { formatNumber, formatPercent } from '../../lib/format';
import { useValueFormat } from './UsageChart';
import { uncachedInput, type ChartTab } from './usageModel';

/** The KPI row for the current tab: totals for the additive tabs, the distribution for the timing tabs. */
export function UsageKpis({ summary, tab }: { summary: UsageSummary | null; tab: ChartTab }) {
  const { t } = useTranslation();
  const locale = useLocale();
  const fmt = useValueFormat();
  const m = summary?.metrics;
  const n = (v: number | undefined) => (m ? formatNumber(locale, v ?? 0) : '-');
  const pct = (v: number | undefined) => (m ? formatPercent(locale, v ?? 0) : '-');
  const errorTone = m && m.errors > 0 ? ('danger' as const) : undefined;

  const dist = (d: UsageDistribution | undefined, format: 'ms' | 'rate') => (
    <>
      <Kpi label={t('usage.avg')} value={m && d ? fmt(format, d.avg) : '-'} />
      <Kpi label={t('usage.min')} value={m && d ? fmt(format, d.min) : '-'} />
      <Kpi label="p95" value={m && d ? fmt(format, d.p95) : '-'} />
      <Kpi label="p99" value={m && d ? fmt(format, d.p99) : '-'} />
      <Kpi label={t('usage.max')} value={m && d ? fmt(format, d.max) : '-'} />
      <Kpi label={t('usage.samples')} value={n(d?.count)} />
    </>
  );

  let cards;
  if (tab === 'latency') cards = dist(m?.totalMsDist, 'ms');
  else if (tab === 'ttft') cards = dist(m?.ttftMsDist, 'ms');
  else if (tab === 'stream') cards = dist(m?.streamMsDist, 'ms');
  else if (tab === 'throughput') cards = dist(m?.throughputDist, 'rate');
  else if (tab === 'calls')
    cards = (
      <>
        <Kpi label={t('usage.tabCalls')} value={n(m?.calls)} />
        <Kpi label={t('usage.succeeded')} value={m ? formatNumber(locale, Math.max(0, m.calls - m.errors)) : '-'} />
        <Kpi label={t('usage.failed')} value={n(m?.errors)} tone={errorTone} />
      </>
    );
  else if (tab === 'cost')
    cards = (
      <>
        <Kpi label={t('usage.tabCost')} value={m ? fmt('usd', m.costUsd) : '-'} />
        <Kpi label={t('usage.tabCalls')} value={n(m?.calls)} />
        <Kpi label={t('usage.costPerCall')} value={m ? fmt('usd', m.calls > 0 ? m.costUsd / m.calls : 0) : '-'} />
      </>
    );
  else
    cards = (
      <>
        <Kpi label={t('usage.totalTokens')} value={m ? fmt('tokens', m.totalTokens) : '-'} />
        <Kpi label={t('usage.seriesPrompt')} value={m ? fmt('tokens', uncachedInput(m)) : '-'} />
        <Kpi label={t('usage.seriesCached')} value={m ? fmt('tokens', m.cachedTokens) : '-'} />
        <Kpi label={t('usage.seriesOutput')} value={m ? fmt('tokens', m.outputTokens) : '-'} />
        <Kpi label={t('usage.tabCost')} value={m ? fmt('usd', m.costUsd) : '-'} />
        <Kpi label={t('usage.tabCalls')} value={n(m?.calls)} />
        <Kpi label={t('usage.cacheHit')} value={pct(m?.cacheHitRate)} />
      </>
    );

  return (
    <div className="kpis" data-testid="usage-kpis">
      {cards}
      <Kpi label={t('usage.errorRate')} value={pct(m?.errorRate)} tone={errorTone} />
    </div>
  );
}

/** The reasons calls failed in the window, most frequent first. */
export function UsageFailures({ errors }: { errors: UsageErrorCount[] }) {
  const { t } = useTranslation();
  return (
    <div className="usage-failures">
      <h3 className="section-title">{t('usage.failureReasons')}</h3>
      {errors.length ? (
        <ul className="failure-list">
          {errors.map((e) => (
            <li key={e.errorCode}>
              <span className="mono">{e.errorCode || t('common.unknown')}</span>
              <span className="muted small">{t('usage.calls', { count: e.count })}</span>
            </li>
          ))}
        </ul>
      ) : (
        <p className="muted small">{t('usage.noFailures')}</p>
      )}
    </div>
  );
}

/** Totals per value of the chosen dimension (model, endpoint, or call kind). */
export function UsageBreakdown({ rows, dimension }: { rows: UsageBreakdownRow[]; dimension: string }) {
  const { t } = useTranslation();
  const locale = useLocale();
  const fmt = useValueFormat();
  const columns: Column<UsageBreakdownRow>[] = [
    {
      id: 'value',
      mobile: 'title',
      header: dimension,
      pinned: true,
      className: 'mono',
      sortValue: (r) => r.value,
      render: (r) => r.value || t('common.unknown'),
    },
    {
      id: 'tokens',
      header: t('usage.totalTokens'),
      className: 'num',
      sortValue: (r) => r.metrics.totalTokens,
      render: (r) => formatNumber(locale, r.metrics.totalTokens),
    },
    {
      id: 'calls',
      mobile: 'meta',
      header: t('usage.tabCalls'),
      className: 'num',
      sortValue: (r) => r.metrics.calls,
      render: (r) => formatNumber(locale, r.metrics.calls),
    },
    {
      id: 'cost',
      header: t('usage.tabCost'),
      className: 'num',
      sortValue: (r) => r.metrics.costUsd,
      render: (r) => fmt('usd', r.metrics.costUsd),
    },
    {
      id: 'errors',
      header: t('usage.errorRate'),
      className: 'num',
      sortValue: (r) => r.metrics.errorRate,
      render: (r) => formatPercent(locale, r.metrics.errorRate),
    },
    {
      id: 'latency',
      header: t('usage.avgLatency'),
      className: 'num',
      hideBelow: 'lg',
      sortValue: (r) => r.metrics.avgTotalMs,
      render: (r) => fmt('ms', r.metrics.avgTotalMs),
    },
    {
      id: 'ttft',
      header: t('usage.tabTtft'),
      className: 'num',
      defaultHidden: true,
      sortValue: (r) => r.metrics.avgTtftMs,
      render: (r) => fmt('ms', r.metrics.avgTtftMs),
    },
  ];
  return (
    <section className="section">
      <h2 className="section-title">{t('usage.breakdownTitle', { dimension })}</h2>
      <DataTable
        tableId="usage-breakdown"
        caption={t('usage.breakdownTitle', { dimension })}
        columns={columns}
        rows={rows}
        rowKey={(r) => r.dimension + ':' + r.value}
        empty={<EmptyState icon="chart" title={t('usage.empty')} />}
      />
    </section>
  );
}

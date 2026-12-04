import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useSearchParams } from 'react-router';
import {
  ALL_ROWS,
  mux,
  type UsageBreakdownRow,
  type UsageBucket,
  type UsageErrorCount,
  type UsageFiltersDto,
  type UsageHeatmap as Heatmap,
  type UsageSeries,
  type UsageSummary,
} from '../../api';
import { Banner } from '../../components/Banner';
import { ErrorBanner } from '../../components/ErrorBanner';
import { Icon } from '../../components/Icon';
import { PageHeader } from '../../components/PageHeader';
import { Loading } from '../../components/Spinner';
import { usePageTitle } from '../../context/PageTitleContext';
import { useToast } from '../../context/ToastContext';
import { useLocale } from '../../i18n/runtime';
import { downloadText } from '../../lib/download';
import { formatDateTime } from '../../lib/format';
import { UsageBreakdown, UsageFailures, UsageKpis } from './UsagePanels';
import { UsageChart } from './UsageChart';
import { UsageEvents } from './UsageEvents';
import { UsageHeatmap } from './UsageHeatmap';
import {
  BREAKDOWN_DIMENSION,
  CHART_TABS,
  DIMENSIONS,
  USAGE_RANGES,
  bucketWidth,
  chartCsv,
  chartModel,
  drillWindow,
  hasData,
  isRange,
  usageQuery,
  type ChartTab,
  type Dimension,
  type DrillWindow,
  type SplitMetric,
  type UsageFilterState,
} from './usageModel';

const RANGE_KEYS: Record<string, string> = {
  hour: 'usage.rangeHour',
  day: 'usage.rangeDay',
  week: 'usage.rangeWeek',
  month: 'usage.rangeMonth',
  quarter: 'usage.rangeQuarter',
  year: 'usage.rangeYear',
  all: 'usage.rangeAll',
};
const TAB_KEYS: Record<ChartTab, string> = {
  tokens: 'usage.tabTokens',
  calls: 'usage.tabCalls',
  cost: 'usage.tabCost',
  split: 'usage.tabSplit',
  latency: 'usage.tabLatency',
  ttft: 'usage.tabTtft',
  stream: 'usage.tabStream',
  throughput: 'usage.tabThroughput',
  heatmap: 'usage.tabHeatmap',
};
const DIMENSION_KEYS: Record<Dimension, string> = {
  model: 'usage.dimModel',
  endpoint: 'usage.dimEndpoint',
  provider: 'usage.dimProvider',
  callkind: 'usage.dimCallKind',
};
const METRIC_KEYS: Record<SplitMetric, string> = {
  tokens: 'usage.tabTokens',
  calls: 'usage.tabCalls',
  cost: 'usage.tabCost',
};

interface UsageData {
  summary: UsageSummary | null;
  buckets: UsageBucket[];
  split: UsageSeries[];
  breakdown: UsageBreakdownRow[];
  errors: UsageErrorCount[];
  heatmap: Heatmap | null;
}

const EMPTY: UsageData = { summary: null, buckets: [], split: [], breakdown: [], errors: [], heatmap: null };

/**
 * Usage analytics over the shared usage database every mux surface writes: KPIs, a chart per measure (tokens, calls,
 * cost, a split by model, endpoint, provider, or call kind, latency, time to first token, streaming, throughput, and
 * a heatmap), the breakdown and failure reasons, and the calls themselves. Range and filters live in the URL.
 */
export function UsagePage() {
  const { t } = useTranslation();
  const locale = useLocale();
  const toast = useToast();
  usePageTitle(t('usage.title'));
  const [params, setParams] = useSearchParams();
  const rangeParam = params.get('range');
  const filters: UsageFilterState = {
    range: isRange(rangeParam) ? rangeParam : 'day',
    endpoint: params.get('endpoint') ?? '',
    model: params.get('model') ?? '',
    label: params.get('label') ?? '',
    tag: params.get('tag') ?? '',
  };
  const tabParam = params.get('tab') as ChartTab | null;
  const tab: ChartTab = tabParam && CHART_TABS.includes(tabParam) ? tabParam : 'tokens';
  const dimParam = params.get('dim') as Dimension | null;
  const dimension: Dimension = dimParam && DIMENSIONS.includes(dimParam) ? dimParam : 'model';
  const metric = (
    ['tokens', 'calls', 'cost'].includes(params.get('metric') ?? '') ? params.get('metric') : 'tokens'
  ) as SplitMetric;
  const [drill, setDrill] = useState<DrillWindow | null>(null);
  const [options, setOptions] = useState<UsageFiltersDto | null>(null);
  const [data, setData] = useState<UsageData>(EMPTY);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<unknown>(null);
  const generation = useRef(0);
  const baseKey = JSON.stringify(usageQuery(filters));

  const set = (name: string, value: string) => {
    const next = new URLSearchParams(params);
    if (value) next.set(name, value);
    else next.delete(name);
    setParams(next, { replace: true });
  };

  useEffect(() => {
    mux.usage.getUsageFilters().then(setOptions, () => setOptions(null));
  }, []);

  const load = useCallback(async () => {
    const mine = ++generation.current;
    const base = JSON.parse(baseKey) as Record<string, string>;
    setLoading(true);
    setError(null);
    try {
      const tz = new Date().getTimezoneOffset();
      const [summary, buckets, split, breakdown, errors, heatmap] = await Promise.all([
        mux.usage.getUsageSummary(base),
        mux.usage.getUsageTimeseries({ ...base, ...ALL_ROWS }),
        mux.usage.getUsageTimeseriesSplit({ ...base, dimension, top: 6, ...ALL_ROWS }),
        mux.usage.getUsageBreakdown({ ...base, dimension: BREAKDOWN_DIMENSION[dimension], ...ALL_ROWS }),
        mux.usage.getUsageErrors({ ...base, ...ALL_ROWS }),
        mux.usage.getUsageHeatmap({ ...base, tzOffsetMinutes: tz }),
      ]);
      if (mine !== generation.current) return;
      // The server sends every nested record (see api/types.ts), which the SDK types leave optional.
      setData({
        summary: summary as UsageSummary,
        buckets: buckets.items as UsageBucket[],
        split: split.items as UsageSeries[],
        breakdown: breakdown.items as UsageBreakdownRow[],
        errors: errors.items,
        heatmap: heatmap as Heatmap,
      });
    } catch (e) {
      if (mine === generation.current) setError(e);
    } finally {
      if (mine === generation.current) setLoading(false);
    }
  }, [baseKey, dimension]);

  useEffect(() => {
    setDrill(null);
    void load();
  }, [load]);

  const model = useMemo(
    () => chartModel(tab, data.buckets, data.split, metric),
    [tab, data.buckets, data.split, metric],
  );
  const eventsQuery = usageQuery(filters, drill);
  const exportCsv = () => {
    if (!hasData(model)) {
      toast.error(t('usage.exportNone'));
      return;
    }
    const file = 'mux-usage-' + tab + '-' + filters.range + '.csv';
    downloadText(
      file,
      chartCsv(model, (s) => (s.literal ? s.label : t(s.label))),
      'text/csv',
    );
    toast.success(t('usage.exported', { file }));
  };

  const select = (name: string, label: string, values: Array<[string, string]>, allKey: string) => (
    <div className="field filter-field">
      <label htmlFor={'us-' + name}>{label}</label>
      <select
        id={'us-' + name}
        className="select"
        value={params.get(name) ?? ''}
        onChange={(e) => set(name, e.target.value)}
      >
        <option value="">{t(allKey)}</option>
        {values.map(([value, text]) => (
          <option key={value} value={value}>
            {text}
          </option>
        ))}
      </select>
    </div>
  );

  return (
    <div className="page usage-page">
      <PageHeader
        title={t('usage.title')}
        subtitle={t('usage.subtitle')}
        actions={
          <button type="button" className="btn" onClick={() => void load()} disabled={loading}>
            <Icon name="refresh" size={16} />
            {t('common.refresh')}
          </button>
        }
      />
      {options && !options.enabled ? <Banner tone="info">{t('usage.disabled')}</Banner> : null}
      <div className="usage-toolbar">
        <div className="segmented" role="group" aria-label={t('usage.range')}>
          {USAGE_RANGES.map((r) => (
            <button
              key={r}
              type="button"
              aria-pressed={filters.range === r}
              onClick={() => set('range', r === 'day' ? '' : r)}
            >
              {t(RANGE_KEYS[r])}
            </button>
          ))}
        </div>
        <div className="usage-filters">
          {select(
            'endpoint',
            t('usage.endpoint'),
            (options?.endpoints ?? []).map((v) => [v, v]),
            'usage.allEndpoints',
          )}
          {select(
            'model',
            t('usage.colModel'),
            (options?.models ?? []).map((v) => [v, v]),
            'usage.allModels',
          )}
          {options?.labels?.length
            ? select(
                'label',
                t('usage.label'),
                options.labels.map((v) => [v, v]),
                'usage.allLabels',
              )
            : null}
          {options?.tags?.length
            ? select(
                'tag',
                t('usage.tag'),
                options.tags.map((g) => [g.key + ':' + g.value, g.key + ': ' + g.value]),
                'usage.allTags',
              )
            : null}
        </div>
      </div>
      {error ? <ErrorBanner error={error} onRetry={() => void load()} /> : null}
      <UsageKpis summary={data.summary} tab={tab} />
      <section className="section panel">
        <div className="tabs usage-tabs" role="tablist" aria-label={t('usage.charts')}>
          {CHART_TABS.map((id) => (
            <button
              key={id}
              type="button"
              role="tab"
              aria-selected={tab === id}
              onClick={() => set('tab', id === 'tokens' ? '' : id)}
            >
              {id === 'split'
                ? t('usage.tabSplitBy', { metric: t(METRIC_KEYS[metric]), dimension: t(DIMENSION_KEYS[dimension]) })
                : t(TAB_KEYS[id])}
            </button>
          ))}
        </div>
        <div className="chart-head">
          <div className="row">
            {tab === 'split' ? (
              <>
                <label className="small" htmlFor="us-dim">
                  {t('usage.groupBy')}
                </label>
                <select
                  id="us-dim"
                  className="select select-sm"
                  value={dimension}
                  onChange={(e) => set('dim', e.target.value === 'model' ? '' : e.target.value)}
                >
                  {DIMENSIONS.map((d) => (
                    <option key={d} value={d}>
                      {t(DIMENSION_KEYS[d])}
                    </option>
                  ))}
                </select>
                <label className="small" htmlFor="us-metric">
                  {t('usage.metric')}
                </label>
                <select
                  id="us-metric"
                  className="select select-sm"
                  value={metric}
                  onChange={(e) => set('metric', e.target.value === 'tokens' ? '' : e.target.value)}
                >
                  {(['tokens', 'calls', 'cost'] as SplitMetric[]).map((m) => (
                    <option key={m} value={m}>
                      {t(METRIC_KEYS[m])}
                    </option>
                  ))}
                </select>
              </>
            ) : null}
          </div>
          {tab !== 'heatmap' ? (
            <button type="button" className="btn btn-sm" onClick={exportCsv}>
              <Icon name="download" size={15} />
              {t('usage.exportCsv')}
            </button>
          ) : null}
        </div>
        {loading && !data.summary ? (
          <Loading />
        ) : tab === 'heatmap' ? (
          data.heatmap && data.heatmap.calls.some((c) => c > 0) ? (
            <UsageHeatmap data={data.heatmap} onSelect={(start, width) => setDrill(drillWindow(start, width))} />
          ) : (
            <p className="muted chart-empty">{t('usage.empty')}</p>
          )
        ) : hasData(model) ? (
          <UsageChart
            model={model}
            range={filters.range}
            ariaLabel={tab === 'split' ? t('usage.tabSplit') : t(TAB_KEYS[tab])}
            onSelect={(p) => setDrill(drillWindow(p.startMs, bucketWidth(filters.range, data.buckets)))}
          />
        ) : (
          <p className="muted chart-empty">{t('usage.empty')}</p>
        )}
        {tab === 'calls' ? <UsageFailures errors={data.errors} /> : null}
      </section>
      <UsageBreakdown rows={data.breakdown} dimension={t(DIMENSION_KEYS[dimension])} />
      <section className="section">
        <div className="chart-head">
          <h2 className="section-title">
            {drill
              ? t('usage.eventsIn', {
                  from: formatDateTime(locale, drill.fromUtc),
                  to: formatDateTime(locale, drill.toUtc),
                })
              : t('usage.eventsTitle')}
          </h2>
          {drill ? (
            <button type="button" className="btn btn-sm" onClick={() => setDrill(null)}>
              <Icon name="x" size={15} />
              {t('usage.clearDrill')}
            </button>
          ) : null}
        </div>
        <UsageEvents
          query={eventsQuery}
          everything={
            !drill && filters.range === 'all' && !filters.endpoint && !filters.model && !filters.label && !filters.tag
          }
          onChanged={() => void load()}
        />
      </section>
    </div>
  );
}

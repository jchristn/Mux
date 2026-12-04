import { useCallback, useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { mux, type RequestHistoryEntry, type RequestHistorySummary } from '../../api';
import { ActivityChart, ChartHeader } from '../../components/ActivityChart';
import { MethodBadge, StatePill, StatusCodeBadge } from '../../components/Badges';
import { ConfirmModal } from '../../components/ConfirmModal';
import { CopyableId } from '../../components/CopyButton';
import { DataTable, EmptyState, type Column } from '../../components/DataTable';
import { Icon } from '../../components/Icon';
import { JsonViewerModal } from '../../components/JsonViewerModal';
import { Kpi } from '../../components/Kpi';
import { PageHeader } from '../../components/PageHeader';
import { usePageTitle } from '../../context/PageTitleContext';
import { useToast } from '../../context/ToastContext';
import { useServerTable } from '../../hooks/useServerTable';
import { useLocale } from '../../i18n/runtime';
import { rangeToParams, type RangeId } from '../../lib/activityRange';
import {
  formatBytes,
  formatDateTime,
  formatDuration,
  formatNumber,
  formatPercent,
  formatRelativeTime,
} from '../../lib/format';
import { BoolFilter, ClearFilters, SelectFilter, TextFilter, TimeFilters } from './FilterControls';
import {
  METHODS,
  REQUEST_FILTERS,
  filterValues,
  hasFilter,
  pagingOf,
  parseStatus,
  requestFilterQuery,
} from './filterModel';
import { RequestDetailModal } from './RequestDetailModal';

/**
 * Request history (P3.3): every API call this server answered, with KPIs and an activity chart for a time range, a
 * filtered table whose filters live in the URL (the Home page links here with `failed`, `requestId`, `fromUtc` and
 * `toUtc`), an inspector, and deletion of one record or every record matching the filters.
 */
export function RequestHistoryPage() {
  const { t } = useTranslation();
  const locale = useLocale();
  const toast = useToast();
  usePageTitle(t('requests.title'));
  const [rangeId, setRangeId] = useState<RangeId>('day');
  const [rangeParams, setRangeParams] = useState(() => rangeToParams('day'));
  const [summary, setSummary] = useState<RequestHistorySummary | null>(null);
  const [summaryError, setSummaryError] = useState<unknown>(null);
  const [view, setView] = useState<RequestHistoryEntry | null>(null);
  const [json, setJson] = useState<RequestHistoryEntry | null>(null);
  const [remove, setRemove] = useState<RequestHistoryEntry | null>(null);
  const [removeMany, setRemoveMany] = useState<RequestHistoryEntry[] | null>(null);
  const [removeMatching, setRemoveMatching] = useState(false);

  const list = useServerTable<RequestHistoryEntry>('requests', REQUEST_FILTERS, (query) =>
    mux.requestHistory.listRequestHistory({ ...pagingOf(query), ...requestFilterQuery(filterValues(query, REQUEST_FILTERS)) }),
  );
  const { table } = list;
  const filters = requestFilterQuery(table.filters);
  const statusInvalid = parseStatus(table.filters.status ?? '') === null;

  const loadSummary = useCallback(async (id: RangeId) => {
    const p = rangeToParams(id);
    setRangeParams(p);
    setSummaryError(null);
    try {
      setSummary(await mux.requestHistory.summarizeRequestHistory(p));
    } catch (e) {
      setSummary(null);
      setSummaryError(e);
    }
  }, []);

  useEffect(() => {
    void loadSummary(rangeId);
  }, [rangeId, loadSummary]);

  const reloadAll = async () => {
    await list.reload();
    await loadSummary(rangeId);
  };

  const total = summary?.totalCount ?? 0;
  const columns: Column<RequestHistoryEntry>[] = [
    {
      id: 'when',
      mobile: 'meta',
      header: t('requests.colWhen'),
      sortKey: 'createdUtc',
      pinned: true,
      className: 'nowrap',
      render: (r) => (
        <span title={formatDateTime(locale, r.createdUtc)}>{formatRelativeTime(locale, r.createdUtc)}</span>
      ),
    },
    {
      id: 'method',
      mobile: 'badge',
      header: t('requests.colMethod'),
      sortKey: 'method',
      render: (r) => <MethodBadge method={r.method} />,
    },
    {
      id: 'path',
      mobile: 'title',
      header: t('requests.colPath'),
      sortKey: 'path',
      pinned: true,
      render: (r) => (
        <span className="mono truncate" title={r.path + (r.query ? '?' + r.query : '')}>
          {r.path}
        </span>
      ),
    },
    {
      id: 'status',
      mobile: 'badge',
      header: t('requests.colStatus'),
      sortKey: 'statusCode',
      render: (r) => <StatusCodeBadge code={r.statusCode} />,
    },
    {
      id: 'duration',
      mobile: 'meta',
      header: t('requests.colDuration'),
      sortKey: 'durationMs',
      className: 'num',
      render: (r) => formatDuration(locale, r.durationMs),
    },
    {
      id: 'relayed',
      header: t('requests.colRelayed'),
      render: (r) => (r.isRelayed ? <StatePill tone="info" label={t('requests.relayed')} /> : null),
    },
    { id: 'source', header: t('requests.sourceIp'), className: 'mono', hideBelow: 'lg', render: (r) => r.sourceIp },
    {
      id: 'auth',
      header: t('requests.authScheme'),
      className: 'mono',
      defaultHidden: true,
      render: (r) => r.authScheme,
    },
    {
      id: 'size',
      header: t('requests.colSize'),
      className: 'num',
      defaultHidden: true,
      render: (r) => formatBytes(locale, r.responseBytes),
    },
    {
      id: 'requestId',
      header: t('requests.requestId'),
      defaultHidden: true,
      render: (r) => <CopyableId value={r.requestId} />,
    },
  ];

  return (
    <div className="page">
      <PageHeader title={t('requests.title')} subtitle={t('requests.subtitle')} />
      <div className="kpis" data-testid="requests-kpis">
        <Kpi label={t('requests.kpiTotal')} value={summary ? formatNumber(locale, total) : '-'} />
        <Kpi
          label={t('requests.kpiFailures')}
          value={summary ? formatNumber(locale, summary.totalFailure) : '-'}
          tone={summary?.totalFailure ? 'danger' : undefined}
        />
        <Kpi
          label={t('requests.kpiSuccessRate')}
          value={total ? formatPercent(locale, (summary?.totalSuccess ?? 0) / total) : '-'}
        />
        <Kpi
          label={t('requests.kpiAverage')}
          value={summary ? formatDuration(locale, summary.averageDurationMs) : '-'}
        />
      </div>
      <section className="section panel">
        <ChartHeader rangeId={rangeId} onRange={setRangeId} onRefresh={() => void loadSummary(rangeId)} />
        {summaryError ? <p className="small muted">{t('requests.summaryUnavailable')}</p> : null}
        <ActivityChart
          height={260}
          summary={summary}
          params={rangeParams}
          rangeId={rangeId}
          onBucketClick={(b) => {
            table.setFilter('fromUtc', b.bucketStartUtc);
            table.setFilter('toUtc', b.bucketEndUtc);
          }}
        />
      </section>
      <DataTable
        tableId="requests"
        caption={t('requests.title')}
        columns={columns}
        rows={list.data?.items ?? []}
        rowKey={(r) => r.id}
        loading={list.loading}
        error={list.error}
        onRetry={list.reload}
        onRefresh={() => void reloadAll()}
        paging={list.paging}
        onRowClick={setView}
        toolbarExtra={
          <button
            type="button"
            className="btn btn-sm"
            onClick={() => setRemoveMatching(true)}
            disabled={!list.data?.totalCount}
          >
            <Icon name="trash" size={15} />
            {t('requests.deleteMatching')}
          </button>
        }
        rowActions={(r) => [
          { label: t('common.view'), icon: 'eye', onSelect: () => setView(r) },
          { label: t('common.viewJson'), icon: 'braces', onSelect: () => setJson(r) },
          {
            label: t('common.delete'),
            icon: 'trash',
            danger: true,
            separatorBefore: true,
            onSelect: () => setRemove(r),
          },
        ]}
        selectable
        bulkActions={(selected, done) => (
          <button
            type="button"
            className="btn btn-sm btn-danger"
            onClick={() => {
              setRemoveMany(selected);
              done();
            }}
          >
            <Icon name="trash" size={14} />
            {t('table.deleteSelected')}
          </button>
        )}
        filters={
          <>
            <SelectFilter
              table={table}
              name="method"
              id="rh-method"
              label={t('requests.method')}
              options={METHODS.map((m) => [m, m])}
            />
            <TextFilter
              table={table}
              name="status"
              id="rh-status"
              label={t('requests.status')}
              placeholder={t('requests.statusPlaceholder')}
            />
            <BoolFilter table={table} name="failed" id="rh-failed" label={t('requests.failedOnly')} />
            <TextFilter
              table={table}
              name="pathContains"
              id="rh-path"
              label={t('requests.pathContains')}
              placeholder="/v3.0/api/"
              mono
            />
            <TextFilter
              table={table}
              name="requestId"
              id="rh-request"
              label={t('requests.requestId')}
              placeholder="req_"
              mono
            />
            <BoolFilter table={table} name="isRelayed" id="rh-relayed" label={t('requests.colRelayed')} />
            <TextFilter table={table} name="minDurationMs" id="rh-min" label={t('requests.minDuration')} numeric />
            <TextFilter table={table} name="maxDurationMs" id="rh-max" label={t('requests.maxDuration')} numeric />
            <TimeFilters table={table} idPrefix="rh" />
            <ClearFilters table={table} />
          </>
        }
        notices={statusInvalid ? <p className="small warning-text">{t('requests.statusInvalid')}</p> : null}
        empty={
          table.filtered ? (
            <EmptyState icon="search" title={t('table.noMatches')} />
          ) : (
            <EmptyState icon="activity" title={t('requests.empty')} body={t('requests.emptyBody')} />
          )
        }
      />
      {view ? <RequestDetailModal entry={view} onClose={() => setView(null)} /> : null}
      {json ? (
        <JsonViewerModal title={json.method + ' ' + json.path} value={json} onClose={() => setJson(null)} />
      ) : null}
      {remove ? (
        <ConfirmModal
          title={t('requests.deleteTitle')}
          body={t('requests.deleteBody', { method: remove.method, path: remove.path })}
          confirmLabel={t('common.delete')}
          danger
          onClose={() => setRemove(null)}
          onConfirm={async () => {
            await mux.requestHistory.deleteRequestHistoryEntry(remove.id);
            toast.success(t('common.deleted'));
            await reloadAll();
          }}
        />
      ) : null}
      {removeMany ? (
        <ConfirmModal
          title={t('requests.deleteManyTitle', { count: removeMany.length })}
          body={t('requests.deleteManyBody')}
          confirmLabel={t('common.delete')}
          danger
          onClose={() => setRemoveMany(null)}
          onConfirm={async () => {
            const results = await Promise.allSettled(removeMany.map((r) => mux.requestHistory.deleteRequestHistoryEntry(r.id)));
            const failed = results.filter((r) => r.status === 'rejected').length;
            if (failed) toast.error(t('table.bulkPartial', { count: failed }));
            else toast.success(t('table.bulkDone', { count: removeMany.length }));
            await reloadAll();
          }}
        />
      ) : null}
      {removeMatching ? (
        <ConfirmModal
          title={t('requests.deleteMatchingTitle', { count: list.data?.totalCount ?? 0 })}
          body={hasFilter(filters) ? t('requests.deleteMatchingBody') : t('requests.deleteEverythingBody')}
          confirmLabel={t('common.delete')}
          danger
          onClose={() => setRemoveMatching(false)}
          onConfirm={async () => {
            const result = await mux.requestHistory.deleteRequestHistory(filters);
            toast.success(t('requests.deletedCount', { count: result?.deletedCount ?? 0 }));
            await reloadAll();
          }}
        />
      ) : null}
    </div>
  );
}

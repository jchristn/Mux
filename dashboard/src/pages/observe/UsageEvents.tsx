import { useCallback, useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { mux, type UsageEventRow } from '../../api';
import { StatePill } from '../../components/Badges';
import { ConfirmModal } from '../../components/ConfirmModal';
import { DataTable, EmptyState, type Column } from '../../components/DataTable';
import { DetailModal } from '../../components/DetailModal';
import { Icon } from '../../components/Icon';
import { JsonViewerModal } from '../../components/JsonViewerModal';
import { useToast } from '../../context/ToastContext';
import { useLocale } from '../../i18n/runtime';
import type { Page } from '../../types';
import { formatDateTime, formatDuration, formatNumber, formatRelativeTime } from '../../lib/format';
import { useValueFormat } from './UsageChart';

type Query = Record<string, string | number | undefined>;

/**
 * The model calls behind the charts: paged, newest first, for the page's filters (or the selected bar or cell),
 * with an inspector and deletion of one call or every call in the current selection.
 */
export function UsageEvents({
  query,
  everything,
  onChanged,
}: {
  query: Query;
  everything: boolean;
  onChanged: () => void;
}) {
  const { t } = useTranslation();
  const locale = useLocale();
  const toast = useToast();
  const fmt = useValueFormat();
  const [pageNumber, setPageNumber] = useState(1);
  const [pageSize, setPageSize] = useState(25);
  const [data, setData] = useState<Page<UsageEventRow> | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<unknown>(null);
  const [view, setView] = useState<UsageEventRow | null>(null);
  const [json, setJson] = useState<UsageEventRow | null>(null);
  const [remove, setRemove] = useState<UsageEventRow | null>(null);
  const [removeMatching, setRemoveMatching] = useState(false);
  const key = JSON.stringify(query);
  const generation = useRef(0);

  useEffect(() => setPageNumber(1), [key]);

  const load = useCallback(async () => {
    const mine = ++generation.current;
    setLoading(true);
    setError(null);
    try {
      const page = await mux.usage.listUsageEvents({ ...(JSON.parse(key) as Query), pageNumber, pageSize });
      if (mine === generation.current) setData(page);
    } catch (e) {
      if (mine === generation.current) setError(e);
    } finally {
      if (mine === generation.current) setLoading(false);
    }
  }, [key, pageNumber, pageSize]);

  useEffect(() => {
    void load();
  }, [load]);

  const tokens = (n: number | null | undefined) => formatNumber(locale, n ?? 0);
  const ms = (n: number | null | undefined) => (n === null || n === undefined ? '' : formatDuration(locale, n));
  const columns: Column<UsageEventRow>[] = [
    {
      id: 'when',
      mobile: 'meta',
      header: t('usage.colWhen'),
      pinned: true,
      className: 'nowrap',
      render: (e) => (
        <span title={formatDateTime(locale, e.timestampUnixMs)}>{formatRelativeTime(locale, e.timestampUnixMs)}</span>
      ),
    },
    {
      id: 'model',
      mobile: 'title',
      header: t('usage.colModel'),
      pinned: true,
      render: (e) => (
        <div className="cell-stack">
          <div className="cell-title mono">{e.model}</div>
          <div className="cell-sub">{e.endpointName}</div>
        </div>
      ),
    },
    { id: 'kind', header: t('usage.colKind'), className: 'mono', hideBelow: 'lg', render: (e) => e.callKind },
    {
      id: 'status',
      mobile: 'badge',
      header: t('usage.colStatus'),
      render: (e) =>
        e.success ? (
          <StatePill tone="success" label={t('usage.succeeded')} />
        ) : (
          <StatePill tone="danger" label={t('usage.failed')} title={e.errorCode ?? undefined} />
        ),
    },
    { id: 'in', header: t('usage.colInput'), className: 'num', render: (e) => tokens(e.inputTokens) },
    {
      id: 'cached',
      header: t('usage.colCached'),
      className: 'num',
      defaultHidden: true,
      render: (e) => tokens(e.cachedTokens),
    },
    { id: 'out', header: t('usage.colOutput'), className: 'num', render: (e) => tokens(e.outputTokens) },
    { id: 'total', mobile: 'meta', header: t('usage.colDuration'), className: 'num', render: (e) => ms(e.totalMs) },
    {
      id: 'ttft',
      header: t('usage.colTtft'),
      className: 'num',
      defaultHidden: true,
      render: (e) => ms(e.timeToFirstTokenMs),
    },
    { id: 'cost', header: t('usage.colCost'), className: 'num', render: (e) => fmt('usd', e.costUsd ?? 0) },
    {
      id: 'session',
      header: t('usage.colSession'),
      defaultHidden: true,
      render: (e) => (e.sessionId ? <span className="mono truncate">{e.sessionId}</span> : null),
    },
  ];

  return (
    <>
      <DataTable
        tableId="usage-events"
        caption={t('usage.eventsTitle')}
        columns={columns}
        rows={data?.items ?? []}
        rowKey={(e) => String(e.id)}
        loading={loading}
        error={error}
        onRetry={load}
        onRefresh={load}
        paging={{
          pageNumber,
          pageSize,
          totalCount: data?.totalCount ?? 0,
          onPageChange: setPageNumber,
          onPageSizeChange: (size) => {
            setPageSize(size);
            setPageNumber(1);
          },
        }}
        onRowClick={setView}
        toolbarExtra={
          <button
            type="button"
            className="btn btn-sm"
            onClick={() => setRemoveMatching(true)}
            disabled={!data?.totalCount}
          >
            <Icon name="trash" size={15} />
            {t('usage.deleteMatching')}
          </button>
        }
        rowActions={(e) => [
          { label: t('common.view'), icon: 'eye', onSelect: () => setView(e) },
          { label: t('common.viewJson'), icon: 'braces', onSelect: () => setJson(e) },
          {
            label: t('common.delete'),
            icon: 'trash',
            danger: true,
            separatorBefore: true,
            onSelect: () => setRemove(e),
          },
        ]}
        empty={<EmptyState icon="chart" title={t('usage.eventsEmpty')} />}
      />
      {view ? (
        <DetailModal
          title={view.model}
          id={String(view.id)}
          onClose={() => setView(null)}
          json={view}
          sections={[
            {
              title: t('usage.sectionCall'),
              rows: [
                { label: t('usage.colWhen'), value: formatDateTime(locale, view.timestampUnixMs) },
                { label: t('usage.endpoint'), value: view.endpointName },
                { label: t('usage.adapter'), value: view.adapterType, mono: true },
                { label: t('usage.colKind'), value: view.callKind, mono: true },
                { label: t('usage.command'), value: view.command, mono: true },
                { label: t('usage.colStatus'), value: view.success ? t('usage.succeeded') : t('usage.failed') },
                { label: t('usage.errorCode'), value: view.errorCode, mono: true },
                { label: t('usage.finishReason'), value: view.finishReason, mono: true },
                {
                  label: t('usage.colSession'),
                  value: view.sessionId ? (
                    <Link to={'/chat?session=' + encodeURIComponent(view.sessionId)} className="mono">
                      {view.sessionId}
                    </Link>
                  ) : null,
                },
                { label: t('usage.run'), value: view.runId, mono: true },
              ],
            },
            {
              title: t('usage.sectionTokens'),
              rows: [
                { label: t('usage.colInput'), value: tokens(view.inputTokens) },
                { label: t('usage.colCached'), value: tokens(view.cachedTokens) },
                { label: t('usage.colOutput'), value: tokens(view.outputTokens) },
                { label: t('usage.reasoning'), value: tokens(view.reasoningTokens) },
                { label: t('usage.colCost'), value: fmt('usd', view.costUsd ?? 0) },
              ],
            },
            {
              title: t('usage.sectionTiming'),
              rows: [
                { label: t('usage.colDuration'), value: ms(view.totalMs) },
                { label: t('usage.colTtft'), value: ms(view.timeToFirstTokenMs) },
                { label: t('usage.streaming'), value: ms(view.streamingMs) },
                {
                  label: t('usage.tabThroughput'),
                  value: view.tokensPerSecond ? fmt('rate', view.tokensPerSecond) : null,
                },
              ],
            },
          ]}
        />
      ) : null}
      {json ? <JsonViewerModal title={json.model} value={json} onClose={() => setJson(null)} /> : null}
      {remove ? (
        <ConfirmModal
          title={t('usage.deleteTitle')}
          body={t('usage.deleteBody', { model: remove.model, when: formatDateTime(locale, remove.timestampUnixMs) })}
          confirmLabel={t('common.delete')}
          danger
          onClose={() => setRemove(null)}
          onConfirm={async () => {
            await mux.usage.deleteUsageEvent(String(remove.id));
            toast.success(t('common.deleted'));
            onChanged();
            await load();
          }}
        />
      ) : null}
      {removeMatching ? (
        <ConfirmModal
          title={t('usage.deleteMatchingTitle', { count: data?.totalCount ?? 0 })}
          body={everything ? t('usage.deleteEverythingBody') : t('usage.deleteMatchingBody')}
          confirmLabel={t('common.delete')}
          danger
          onClose={() => setRemoveMatching(false)}
          onConfirm={async () => {
            const result = await mux.usage.deleteUsageEvents(query);
            toast.success(t('requests.deletedCount', { count: result?.deletedCount ?? 0 }));
            onChanged();
            await load();
          }}
        />
      ) : null}
    </>
  );
}

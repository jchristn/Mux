import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, auditApi, type AuditRecord } from '../../api';
import { MethodBadge, StatePill, StatusCodeBadge } from '../../components/Badges';
import { ConfirmModal } from '../../components/ConfirmModal';
import { CopyableId } from '../../components/CopyButton';
import { DataTable, EmptyState, type Column } from '../../components/DataTable';
import { DetailModal } from '../../components/DetailModal';
import { Icon } from '../../components/Icon';
import { JsonViewerModal } from '../../components/JsonViewerModal';
import { PageHeader } from '../../components/PageHeader';
import { usePageTitle } from '../../context/PageTitleContext';
import { useToast } from '../../context/ToastContext';
import { useServerTable } from '../../hooks/useServerTable';
import { useLocale } from '../../i18n/runtime';
import { formatDateTime, formatRelativeTime } from '../../lib/format';
import { BoolFilter, ClearFilters, FilterField, SelectFilter, TextFilter, TimeFilters } from './FilterControls';
import { AUDIT_FILTERS, auditFilterQuery, filterValues, hasFilter, pagingOf } from './filterModel';

/** Catalog keys for the event types the server records (Mux.Server/Administration/AuditEventTypes.cs). */
const EVENT_KEYS: Record<string, string> = {
  'auth.sign_in': 'audit.event.signIn',
  'auth.sign_out': 'audit.event.signOut',
  'auth.failure': 'audit.event.authFailure',
  'auth.rate_limited': 'audit.event.rateLimited',
  'auth.websocket_denied': 'audit.event.websocketDenied',
  'auth.key_changed': 'audit.event.keyChanged',
  'access.denied': 'audit.event.accessDenied',
  'settings.update': 'audit.event.settingsUpdated',
  'server.restart': 'audit.event.serverRestart',
  'cloud.sign_in': 'audit.event.cloudSignIn',
  'cloud.sign_out': 'audit.event.cloudSignOut',
  'sync.enable': 'audit.event.syncEnabled',
  'sync.disable': 'audit.event.syncDisabled',
  'sync.unlock': 'audit.event.syncUnlocked',
  'sync.reset': 'audit.event.syncReset',
  'endpoints.export_unmasked': 'audit.event.endpointsExported',
  'audit.delete': 'audit.event.auditDeleted',
};

/** Prefix filters offered in the event type list (a value ending in a dot matches every type under it). */
const EVENT_PREFIXES = ['auth.', 'access.', 'settings.', 'server.', 'cloud.', 'sync.', 'endpoints.', 'audit.'];

const RESULT_KEYS: Record<string, string> = {
  success: 'audit.resultSuccess',
  failure: 'audit.resultFailure',
  denied: 'audit.resultDenied',
};

function ResultPill({ result }: { result: string }) {
  const { t } = useTranslation();
  const tone =
    result === 'success' ? 'success' : result === 'denied' ? 'warning' : result === 'failure' ? 'danger' : 'neutral';
  return <StatePill tone={tone} label={RESULT_KEYS[result] ? t(RESULT_KEYS[result]) : result} />;
}

/**
 * The audit log (P3.3): security-relevant events (sign-in, denied access, settings changes, restarts, cloud and sync
 * changes) with filters in the URL, an inspector, and deletion. Deleting is itself recorded as `audit.delete`.
 */
export function AuditPage() {
  const { t } = useTranslation();
  const locale = useLocale();
  const toast = useToast();
  usePageTitle(t('audit.title'));
  const [view, setView] = useState<AuditRecord | null>(null);
  const [json, setJson] = useState<AuditRecord | null>(null);
  const [remove, setRemove] = useState<AuditRecord[] | null>(null);
  const [removeMatching, setRemoveMatching] = useState(false);
  const list = useServerTable<AuditRecord>('audit', AUDIT_FILTERS, (query) =>
    auditApi.list(api, { ...pagingOf(query), ...auditFilterQuery(filterValues(query, AUDIT_FILTERS)) }),
  );
  const { table } = list;
  const filters = auditFilterQuery(table.filters);
  const eventName = (type: string) => (EVENT_KEYS[type] ? t(EVENT_KEYS[type]) : type);

  const columns: Column<AuditRecord>[] = [
    {
      id: 'when',
      mobile: 'meta',
      header: t('audit.colWhen'),
      sortKey: 'createdUtc',
      pinned: true,
      className: 'nowrap',
      render: (r) => (
        <span title={formatDateTime(locale, r.createdUtc)}>{formatRelativeTime(locale, r.createdUtc)}</span>
      ),
    },
    {
      id: 'event',
      mobile: 'title',
      header: t('audit.colEvent'),
      sortKey: 'eventType',
      pinned: true,
      render: (r) => (
        <div className="cell-stack">
          <div className="cell-title">{eventName(r.eventType)}</div>
          <div className="cell-sub mono">{r.eventType}</div>
        </div>
      ),
    },
    {
      id: 'result',
      mobile: 'badge',
      header: t('audit.colResult'),
      sortKey: 'result',
      render: (r) => <ResultPill result={r.result} />,
    },
    { id: 'principal', header: t('audit.colPrincipal'), className: 'mono', render: (r) => r.principal },
    { id: 'source', header: t('audit.colSource'), className: 'mono', hideBelow: 'lg', render: (r) => r.sourceIp },
    {
      id: 'status',
      header: t('audit.colStatus'),
      sortKey: 'statusCode',
      defaultHidden: true,
      render: (r) => (r.statusCode ? <StatusCodeBadge code={r.statusCode} /> : null),
    },
    {
      id: 'relayed',
      header: t('requests.colRelayed'),
      render: (r) => (r.isRelayed ? <StatePill tone="info" label={t('requests.relayed')} /> : null),
    },
    {
      id: 'reason',
      header: t('audit.colReason'),
      defaultHidden: true,
      render: (r) => <span className="truncate">{r.reason}</span>,
    },
    {
      id: 'requestId',
      header: t('requests.requestId'),
      defaultHidden: true,
      render: (r) => (r.requestId ? <CopyableId value={r.requestId} /> : null),
    },
  ];

  return (
    <div className="page">
      <PageHeader title={t('audit.title')} subtitle={t('audit.subtitle')} />
      <DataTable
        tableId="audit"
        caption={t('audit.title')}
        columns={columns}
        rows={list.data?.items ?? []}
        rowKey={(r) => r.id}
        loading={list.loading}
        error={list.error}
        onRetry={list.reload}
        onRefresh={list.reload}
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
            {t('audit.deleteMatching')}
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
            onSelect: () => setRemove([r]),
          },
        ]}
        selectable
        bulkActions={(selected, done) => (
          <button
            type="button"
            className="btn btn-sm btn-danger"
            onClick={() => {
              setRemove(selected);
              done();
            }}
          >
            <Icon name="trash" size={14} />
            {t('table.deleteSelected')}
          </button>
        )}
        filters={
          <>
            <FilterField id="au-event" label={t('audit.eventType')} wide>
              <input
                id="au-event"
                className="input mono"
                list="au-event-types"
                placeholder={t('audit.eventTypePlaceholder')}
                spellCheck={false}
                value={table.filters.eventType ?? ''}
                onChange={(e) => table.setFilter('eventType', e.target.value)}
              />
              <datalist id="au-event-types">
                {EVENT_PREFIXES.map((p) => (
                  <option key={p} value={p} />
                ))}
                {Object.keys(EVENT_KEYS).map((type) => (
                  <option key={type} value={type}>
                    {eventName(type)}
                  </option>
                ))}
              </datalist>
            </FilterField>
            <SelectFilter
              table={table}
              name="result"
              id="au-result"
              label={t('audit.colResult')}
              options={Object.entries(RESULT_KEYS).map(([value, key]) => [value, t(key)])}
            />
            <TextFilter
              table={table}
              name="sourceIp"
              id="au-source"
              label={t('audit.colSource')}
              placeholder="127.0.0.1"
              mono
            />
            <TextFilter
              table={table}
              name="requestId"
              id="au-request"
              label={t('requests.requestId')}
              placeholder="req_"
              mono
            />
            <BoolFilter table={table} name="isRelayed" id="au-relayed" label={t('requests.colRelayed')} />
            <TimeFilters table={table} idPrefix="au" />
            <ClearFilters table={table} />
          </>
        }
        empty={
          table.filtered ? (
            <EmptyState icon="search" title={t('table.noMatches')} />
          ) : (
            <EmptyState icon="shield" title={t('audit.empty')} body={t('audit.emptyBody')} />
          )
        }
      />
      {view ? (
        <DetailModal
          title={eventName(view.eventType)}
          id={view.id}
          onClose={() => setView(null)}
          json={view}
          sections={[
            {
              title: t('audit.sectionEvent'),
              rows: [
                { label: t('audit.eventType'), value: view.eventType, mono: true },
                { label: t('audit.colResult'), value: <ResultPill result={view.result} /> },
                { label: t('audit.colReason'), value: view.reason },
                { label: t('audit.colWhen'), value: formatDateTime(locale, view.createdUtc) },
                { label: t('audit.resource'), value: view.resource, mono: true },
                { label: t('audit.detail'), value: view.detail, block: !!view.detail },
              ],
            },
            {
              title: t('audit.sectionCaller'),
              rows: [
                { label: t('audit.colPrincipal'), value: view.principal, mono: true },
                { label: t('requests.authScheme'), value: view.authScheme, mono: true },
                { label: t('audit.colSource'), value: view.sourceIp, mono: true },
                { label: t('requests.colRelayed'), value: view.isRelayed ? t('common.yes') : t('common.no') },
              ],
            },
            {
              title: t('audit.sectionRequest'),
              rows: [
                {
                  label: t('requests.colPath'),
                  value: view.path ? (
                    <span className="row">
                      {view.method ? <MethodBadge method={view.method} /> : null}
                      <span className="mono break-anywhere">{view.path}</span>
                    </span>
                  ) : null,
                },
                {
                  label: t('audit.colStatus'),
                  value: view.statusCode ? <StatusCodeBadge code={view.statusCode} /> : null,
                },
                {
                  label: t('requests.requestId'),
                  value: view.requestId ? <CopyableId value={view.requestId} /> : null,
                },
                { label: t('audit.traceId'), value: view.traceId, mono: true },
              ],
            },
          ]}
        />
      ) : null}
      {json ? <JsonViewerModal title={json.eventType} value={json} onClose={() => setJson(null)} /> : null}
      {remove ? (
        <ConfirmModal
          title={t('audit.deleteTitle', { count: remove.length })}
          body={t('audit.deleteBody')}
          confirmLabel={t('common.delete')}
          danger
          onClose={() => setRemove(null)}
          onConfirm={async () => {
            const results = await Promise.allSettled(remove.map((r) => auditApi.remove(api, r.id)));
            const failed = results.filter((r) => r.status === 'rejected').length;
            if (failed) toast.error(t('table.bulkPartial', { count: failed }));
            else toast.success(t('table.bulkDone', { count: remove.length }));
            await list.reload();
          }}
        />
      ) : null}
      {removeMatching ? (
        <ConfirmModal
          title={t('audit.deleteMatchingTitle', { count: list.data?.totalCount ?? 0 })}
          body={hasFilter(filters) ? t('audit.deleteMatchingBody') : t('audit.deleteEverythingBody')}
          confirmLabel={t('common.delete')}
          danger
          onClose={() => setRemoveMatching(false)}
          onConfirm={async () => {
            const result = await auditApi.removeMatching(api, filters);
            toast.success(t('requests.deletedCount', { count: result?.deletedCount ?? 0 }));
            await list.reload();
          }}
        />
      ) : null}
    </div>
  );
}

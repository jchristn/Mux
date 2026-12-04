import { useTranslation } from 'react-i18next';
import { Link, useNavigate } from 'react-router';
import { api, endpointsApi, type EndpointDto } from '../../api';
import { StatePill } from '../../components/Badges';
import { Banner } from '../../components/Banner';
import { DataTable, EmptyState, type Column } from '../../components/DataTable';
import { Icon } from '../../components/Icon';
import { JsonViewerModal } from '../../components/JsonViewerModal';
import { PageHeader } from '../../components/PageHeader';
import { usePageTitle } from '../../context/PageTitleContext';
import { useLiveReload } from '../../hooks/useLiveReload';
import { useRecordModals } from '../../hooks/useRecordModals';
import { useServerTable } from '../../hooks/useServerTable';

/** The five sync states every surface shows (ENDPOINT_SYNC_PLAN.md 9.9), with their catalog keys and tones. */
const STATES: Array<[string, string, 'neutral' | 'warning' | 'info' | 'success' | 'danger']> = [
  ['sync.stateOff', 'sync.stateOffMeaning', 'neutral'],
  ['sync.stateLocked', 'sync.stateLockedMeaning', 'warning'],
  ['sync.stateSyncing', 'sync.stateSyncingMeaning', 'info'],
  ['sync.stateUpToDate', 'sync.stateUpToDateMeaning', 'success'],
  ['sync.stateAttention', 'sync.stateAttentionMeaning', 'danger'],
];

/** The first-time flow (ENDPOINT_SYNC_PLAN.md 9.10), as catalog keys. */
const STEPS = ['sync.step1', 'sync.step2', 'sync.step3', 'sync.step4'];

/** Controls that arrive with endpoint sync, shown disabled until then. */
const LATER: Array<[string, string, string]> = [
  ['sync.turnOn', 'sync.turnOnHint', 'sync'],
  ['sync.unlock', 'sync.unlockHint', 'key'],
  ['sync.syncNow', 'sync.syncNowHint', 'refresh'],
  ['sync.passphrase', 'sync.passphraseHint', 'lock'],
  ['sync.activity', 'sync.activityHint', 'activity'],
];

/**
 * Endpoint sync, page shell: what sync will do, the first-time flow, and which endpoints would sync and which stay on
 * this machine (`syncExclude`). Sync itself is not in this release, so its controls are shown disabled and marked.
 */
export function SyncPage() {
  const { t } = useTranslation();
  const navigate = useNavigate();
  usePageTitle(t('sync.title'));
  const list = useServerTable<EndpointDto>('sync-endpoints', ['q'], (query) => endpointsApi.list(api, query));
  const modal = useRecordModals<EndpointDto>();
  useLiveReload(['endpoints'], () => void list.reload());

  const columns: Column<EndpointDto>[] = [
    {
      id: 'name',
      header: t('sync.colEndpoint'),
      pinned: true,
      sortKey: 'name',
      render: (e) => <span className="cell-title">{e.name}</span>,
    },
    {
      id: 'model',
      header: t('sync.colModel'),
      sortKey: 'model',
      hideBelow: 'lg',
      render: (e) => <span className="mono">{e.model}</span>,
    },
    {
      id: 'sync',
      header: t('sync.colSync'),
      render: (e) =>
        e.syncExclude ? (
          <StatePill tone="neutral" label={t('sync.thisMachineOnly')} />
        ) : (
          <StatePill tone="info" label={t('sync.eligible')} title={t('sync.eligibleHint')} />
        ),
    },
  ];

  return (
    <div className="page sync-page">
      <PageHeader title={t('sync.title')} subtitle={t('sync.subtitle')} />
      <Banner tone="info" title={t('sync.notYetTitle')}>
        {t('sync.notYetBody')}
      </Banner>

      <div className="home-grid">
        <section className="panel form-stack" aria-labelledby="sync-state-title">
          <h2 id="sync-state-title" className="section-title">
            {t('sync.stateTitle')}
          </h2>
          <div className="row">
            <StatePill tone="neutral" label={t('sync.stateOff')} />
            <span className="muted small">{t('sync.stateOffHint')}</span>
          </div>
          <h3 className="field-label">{t('sync.statesTitle')}</h3>
          <ul className="sync-states">
            {STATES.map(([key, meaning, tone]) => (
              <li key={key}>
                <StatePill tone={tone} label={t(key)} />
                <span className="muted small">{t(meaning)}</span>
              </li>
            ))}
          </ul>
        </section>

        <section className="panel form-stack" aria-labelledby="sync-flow-title">
          <h2 id="sync-flow-title" className="section-title">
            {t('sync.flowTitle')}
          </h2>
          <ol className="steps">
            {STEPS.map((key) => (
              <li key={key}>{t(key)}</li>
            ))}
          </ol>
          <p className="muted small">{t('sync.privacy')}</p>
        </section>
      </div>

      <section className="panel form-stack" aria-labelledby="sync-controls-title" data-testid="sync-controls">
        <h2 id="sync-controls-title" className="section-title">
          {t('sync.controlsTitle')}
        </h2>
        <div className="sync-controls">
          {LATER.map(([label, hint, icon]) => (
            <div key={label} className="sync-control">
              <button type="button" className="btn" disabled aria-describedby={label + '-hint'}>
                <Icon name={icon} size={16} />
                {t(label)}
              </button>
              <span id={label + '-hint'} className="muted small">
                {t(hint)} <StatePill tone="neutral" label={t('sync.notYet')} />
              </span>
            </div>
          ))}
        </div>
      </section>

      <section className="form-stack" aria-labelledby="sync-endpoints-title">
        <h2 id="sync-endpoints-title" className="section-title">
          {t('sync.endpointsTitle')}
        </h2>
        <p className="muted small">
          {t('sync.endpointsHint')} <Link to="/endpoints">{t('sync.manageEndpoints')}</Link>
        </p>
        <DataTable
          tableId="sync-endpoints"
          columns={columns}
          rows={list.data?.items ?? []}
          rowKey={(e) => e.id ?? e.name}
          loading={list.loading}
          error={list.error}
          onRetry={list.reload}
          onRefresh={list.reload}
          paging={list.paging}
          onRowClick={() => navigate('/endpoints')}
          rowActions={(e) => [
            { label: t('sync.openEndpoints'), icon: 'external', onSelect: () => navigate('/endpoints') },
            { label: t('common.viewJson'), icon: 'braces', onSelect: () => modal.open('json', e) },
          ]}
          filters={
            <input
              className="input"
              type="search"
              aria-label={t('common.filterLabel')}
              placeholder={t('common.filterPlaceholder')}
              value={list.table.filters.q}
              onChange={(e) => list.table.setFilter('q', e.target.value)}
            />
          }
          empty={
            list.table.filtered ? (
              t('table.noMatches')
            ) : (
              <EmptyState
                icon="plug"
                title={t('sync.noEndpoints')}
                body={t('sync.noEndpointsBody')}
                action={
                  <Link className="btn btn-primary" to="/endpoints">
                    {t('sync.manageEndpoints')}
                  </Link>
                }
              />
            )
          }
        />
      </section>
      {modal.mode === 'json' && modal.record ? (
        <JsonViewerModal title={modal.record.name} value={modal.record} onClose={modal.close} />
      ) : null}
    </div>
  );
}

import { useCallback, useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { mux, type SearchProviderDto, type SearchSettingsDto } from '../../api';
import { StatePill } from '../../components/Badges';
import { ConfirmModal } from '../../components/ConfirmModal';
import { CopyableId } from '../../components/CopyButton';
import { DataTable, EmptyState, type Column } from '../../components/DataTable';
import { DetailModal } from '../../components/DetailModal';
import { ErrorBanner } from '../../components/ErrorBanner';
import { Icon } from '../../components/Icon';
import { JsonViewerModal } from '../../components/JsonViewerModal';
import { useToast } from '../../context/ToastContext';
import { useRecordModals } from '../../hooks/useRecordModals';
import { useServerTable } from '../../hooks/useServerTable';
import { SearchProviderFormModal } from './SearchProviderFormModal';

/** Web search: the two switches and the provider records (`/search/settings`, `/search/providers`). */
export function SearchPanel({ disabled }: { disabled: boolean }) {
  const { t } = useTranslation();
  const toast = useToast();
  const [settings, setSettings] = useState<SearchSettingsDto | null>(null);
  const [settingsError, setSettingsError] = useState<unknown>(null);
  const [saving, setSaving] = useState(false);
  const list = useServerTable<SearchProviderDto>('search-providers', ['q'], (query) =>
    mux.settings.listSearchProviders(query),
  );
  const modal = useRecordModals<SearchProviderDto>();
  const reloadList = list.reload;

  const loadSettings = useCallback(async () => {
    try {
      setSettings(await mux.settings.getSearchSettings());
      setSettingsError(null);
    } catch (e) {
      setSettingsError(e);
    }
  }, []);

  useEffect(() => {
    void loadSettings();
  }, [loadSettings]);

  const reloadAll = useCallback(() => {
    void loadSettings();
    void reloadList();
  }, [loadSettings, reloadList]);

  const setSwitches = async (enabled: boolean, allowFallback: boolean) => {
    setSaving(true);
    try {
      setSettings(await mux.settings.putSearchSettings({ enabled, allowFallback }));
      toast.success(t('common.saved'));
    } catch (e) {
      toast.error(e);
    } finally {
      setSaving(false);
    }
  };

  const makeDefault = async (p: SearchProviderDto) => {
    try {
      await mux.settings.setDefaultSearchProvider(p.id ?? p.name);
      toast.success(t('search.madeDefault', { name: p.name }));
      reloadAll();
    } catch (e) {
      toast.error(e);
    }
  };

  const columns: Column<SearchProviderDto>[] = [
    {
      id: 'name',
      header: t('search.colName'),
      pinned: true,
      sortKey: 'name',
      render: (p) => (
        <span className="cell-title">
          {p.name}
          {p.isDefault ? <StatePill tone="accent" label={t('search.default')} /> : null}
        </span>
      ),
    },
    {
      id: 'type',
      header: t('search.colType'),
      sortKey: 'providerType',
      render: (p) => <span className="mono">{p.providerType}</span>,
    },
    {
      id: 'enabled',
      header: t('search.colEnabled'),
      render: (p) => (
        <StatePill
          tone={p.enabled ? 'success' : 'neutral'}
          label={p.enabled ? t('common.enabled') : t('common.disabled')}
        />
      ),
    },
    {
      id: 'key',
      header: t('search.colKey'),
      render: (p) => (
        <StatePill
          tone={p.apiKeySet ? 'success' : 'warning'}
          label={p.apiKeySet ? t('common.set') : t('common.notSet')}
        />
      ),
    },
    {
      id: 'endpoint',
      header: t('search.colEndpoint'),
      hideBelow: 'lg',
      render: (p) => <span className="mono truncate">{p.endpoint || t('search.defaultEndpoint')}</span>,
    },
    {
      id: 'id',
      header: t('search.colId'),
      defaultHidden: true,
      render: (p) => (p.id ? <CopyableId value={p.id} /> : null),
    },
  ];

  return (
    <div className="form-stack" data-testid="search-panel">
      <section className="panel form-stack" aria-labelledby="search-switches-title">
        <h2 id="search-switches-title" className="section-title">
          {t('search.title')}
        </h2>
        <p className="muted small">{t('search.subtitle')}</p>
        {settingsError ? <ErrorBanner error={settingsError} onRetry={loadSettings} /> : null}
        {settings ? (
          <div className="form-grid form-grid-2">
            <div className="field">
              <label className="checkbox">
                <input
                  type="checkbox"
                  checked={settings.enabled}
                  disabled={disabled || saving}
                  onChange={(e) => void setSwitches(e.target.checked, settings.allowFallback)}
                />
                <span>{t('search.enabled')}</span>
              </label>
              <span className="field-hint">{t('search.enabledHint')}</span>
            </div>
            <div className="field">
              <label className="checkbox">
                <input
                  type="checkbox"
                  checked={settings.allowFallback}
                  disabled={disabled || saving}
                  onChange={(e) => void setSwitches(settings.enabled, e.target.checked)}
                />
                <span>{t('search.allowFallback')}</span>
              </label>
              <span className="field-hint">{t('search.allowFallbackHint')}</span>
            </div>
          </div>
        ) : null}
      </section>

      <section aria-labelledby="search-providers-title" className="form-stack">
        <h2 id="search-providers-title" className="section-title">
          {t('search.providers')}
        </h2>
        <DataTable
          tableId="search-providers"
          columns={columns}
          rows={list.data?.items ?? []}
          rowKey={(p) => p.id ?? p.name}
          loading={list.loading}
          error={list.error}
          onRetry={list.reload}
          onRefresh={list.reload}
          paging={list.paging}
          addLabel={disabled ? undefined : t('search.add')}
          onAdd={disabled ? undefined : () => modal.open('create')}
          onRowClick={(p) => modal.open(disabled ? 'view' : 'edit', p)}
          rowActions={(p) =>
            modal.actions(p, {
              readOnly: disabled,
              extra: disabled
                ? []
                : [
                    {
                      label: t('search.makeDefault'),
                      icon: 'star',
                      disabled: p.isDefault,
                      onSelect: () => void makeDefault(p),
                    },
                  ],
            })
          }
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
                icon="search"
                title={t('search.empty')}
                body={t('search.emptyBody')}
                action={
                  disabled ? undefined : (
                    <button type="button" className="btn btn-primary" onClick={() => modal.open('create')}>
                      <Icon name="plus" size={16} />
                      {t('search.add')}
                    </button>
                  )
                }
              />
            )
          }
        />
      </section>

      {(modal.mode === 'create' || modal.mode === 'edit') && settings ? (
        <SearchProviderFormModal
          source={modal.record}
          mode={modal.mode}
          providerTypes={settings.providerTypes}
          onClose={modal.close}
          onSaved={() => {
            modal.close();
            reloadAll();
          }}
        />
      ) : null}
      {modal.mode === 'view' && modal.record ? (
        <DetailModal
          title={modal.record.name}
          id={modal.record.id}
          json={modal.record}
          onClose={modal.close}
          onEdit={disabled ? undefined : () => modal.open('edit', modal.record)}
          sections={[
            {
              rows: [
                { label: t('search.type'), value: modal.record.providerType, mono: true },
                {
                  label: t('search.endpoint'),
                  value: modal.record.endpoint || t('search.defaultEndpoint'),
                  mono: true,
                },
                { label: t('search.apiKey'), value: modal.record.apiKeySet ? t('common.set') : t('common.notSet') },
                { label: t('search.colEnabled'), value: modal.record.enabled ? t('common.yes') : t('common.no') },
                { label: t('search.default'), value: modal.record.isDefault ? t('common.yes') : t('common.no') },
                { label: t('search.timeout'), value: t('common.milliseconds', { value: modal.record.timeoutMs }) },
                { label: t('search.revision'), value: modal.record.revision, mono: true },
              ],
            },
          ]}
        />
      ) : null}
      {modal.mode === 'json' && modal.record ? (
        <JsonViewerModal title={modal.record.name} value={modal.record} onClose={modal.close} />
      ) : null}
      {modal.mode === 'delete' && modal.record ? (
        <ConfirmModal
          title={t('search.deleteTitle', { name: modal.record.name })}
          body={t('search.deleteBody')}
          confirmLabel={t('common.delete')}
          danger
          onClose={modal.close}
          onConfirm={async () => {
            await mux.settings.deleteSearchProvider(modal.record!.id ?? modal.record!.name);
            toast.success(t('common.deleted'));
            reloadAll();
          }}
        />
      ) : null}
    </div>
  );
}

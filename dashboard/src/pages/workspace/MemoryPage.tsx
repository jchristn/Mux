import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { mux, type MemoryDto, type MemorySettingsDto } from '../../api';
import { StatePill } from '../../components/Badges';
import { Banner } from '../../components/Banner';
import { ConfirmModal } from '../../components/ConfirmModal';
import { CopyButton } from '../../components/CopyButton';
import { DataTable, EmptyState, type Column } from '../../components/DataTable';
import { DetailModal } from '../../components/DetailModal';
import { Icon } from '../../components/Icon';
import { JsonViewerModal } from '../../components/JsonViewerModal';
import { PageHeader } from '../../components/PageHeader';
import { usePageTitle } from '../../context/PageTitleContext';
import { useToast } from '../../context/ToastContext';
import { useRecordModals } from '../../hooks/useRecordModals';
import { useServerTable } from '../../hooks/useServerTable';
import { useLocale } from '../../i18n/runtime';
import { formatDateTime, formatRelativeTime } from '../../lib/format';
import { MemoryFormModal } from './MemoryFormModal';

/** Saved memories (the facts mux keeps between conversations), per project or global. */
export function MemoryPage() {
  const { t } = useTranslation();
  const locale = useLocale();
  const toast = useToast();
  usePageTitle(t('memory.title'));
  const list = useServerTable<MemoryDto>('memories', ['q', 'scope'], (query) => mux.memory.listMemories(query));
  const modal = useRecordModals<MemoryDto>();
  const [settings, setSettings] = useState<MemorySettingsDto | null>(null);

  useEffect(() => {
    mux.memory.getMemorySettings().then(setSettings, () => setSettings(null));
  }, []);

  const scopeLabel = (m: MemoryDto) => (m.scope === 'global' ? t('memory.scopeGlobal') : t('memory.scopeProject'));
  const columns: Column<MemoryDto>[] = [
    { id: 'name', header: t('memory.colName'), pinned: true, sortKey: 'id', render: (m) => <span className="cell-title">{m.name}</span> },
    {
      id: 'scope',
      header: t('memory.colScope'),
      sortKey: 'scope',
      render: (m) => <StatePill tone={m.scope === 'global' ? 'accent' : 'neutral'} label={scopeLabel(m)} />,
    },
    { id: 'description', header: t('memory.colDescription'), render: (m) => <span className="truncate">{m.description}</span> },
    {
      id: 'updated',
      header: t('memory.colUpdated'),
      sortKey: 'updatedUtc',
      render: (m) => <span title={formatDateTime(locale, m.updatedUtc)}>{formatRelativeTime(locale, m.updatedUtc)}</span>,
    },
    {
      id: 'created',
      header: t('memory.colCreated'),
      sortKey: 'createdUtc',
      defaultHidden: true,
      render: (m) => formatDateTime(locale, m.createdUtc),
    },
  ];

  const add = (
    <button type="button" className="btn btn-primary" onClick={() => modal.open('create')}>
      <Icon name="plus" size={16} />
      {t('memory.add')}
    </button>
  );

  return (
    <div className="page">
      <PageHeader title={t('memory.title')} subtitle={t('memory.subtitle')} />
      {settings ? (
        <section className="panel ws-settings" aria-label={t('memory.settings')} data-testid="memory-settings">
          <StatePill
            tone={settings.enabled ? 'success' : 'warning'}
            label={settings.enabled ? t('memory.enabled') : t('memory.disabled')}
          />
          <span className="muted small">{t('memory.projectFolder')}</span>
          <span className="mono truncate">{settings.workingDirectory}</span>
          <CopyButton value={settings.workingDirectory} label={t('memory.projectFolder')} />
          <span className="muted small">{t('memory.projectKey')}</span>
          <span className="mono">{settings.projectKey}</span>
        </section>
      ) : null}
      {settings && !settings.enabled ? <Banner tone="warning">{t('memory.disabledHint')}</Banner> : null}
      <DataTable
        tableId="memories"
        columns={columns}
        rows={list.data?.items ?? []}
        rowKey={(m) => m.scope + ':' + m.id}
        loading={list.loading}
        error={list.error}
        onRetry={list.reload}
        onRefresh={list.reload}
        paging={list.paging}
        addLabel={t('memory.add')}
        onAdd={() => modal.open('create')}
        onRowClick={(m) => modal.open('edit', m)}
        rowActions={(m) => modal.actions(m)}
        filters={
          <>
            <input
              className="input"
              type="search"
              aria-label={t('common.filterLabel')}
              placeholder={t('common.filterPlaceholder')}
              value={list.table.filters.q}
              onChange={(e) => list.table.setFilter('q', e.target.value)}
            />
            <select
              className="select select-sm"
              aria-label={t('memory.colScope')}
              value={list.table.filters.scope}
              onChange={(e) => list.table.setFilter('scope', e.target.value)}
            >
              <option value="">{t('memory.allScopes')}</option>
              <option value="project">{t('memory.scopeProject')}</option>
              <option value="global">{t('memory.scopeGlobal')}</option>
            </select>
          </>
        }
        empty={
          list.table.filtered ? (
            t('table.noMatches')
          ) : (
            <EmptyState icon="brain" title={t('memory.empty')} body={t('memory.emptyBody')} action={add} />
          )
        }
      />

      {modal.mode === 'create' || modal.mode === 'edit' ? (
        <MemoryFormModal
          source={modal.record}
          mode={modal.mode}
          onClose={modal.close}
          onSaved={() => {
            modal.close();
            void list.reload();
          }}
        />
      ) : null}
      {modal.mode === 'view' && modal.record ? (
        <DetailModal
          title={modal.record.name}
          id={modal.record.id}
          json={modal.record}
          onClose={modal.close}
          onEdit={() => modal.open('edit', modal.record)}
          sections={[
            {
              rows: [
                { label: t('memory.colScope'), value: scopeLabel(modal.record) },
                { label: t('memory.colDescription'), value: modal.record.description },
                { label: t('memory.colCreated'), value: formatDateTime(locale, modal.record.createdUtc) },
                { label: t('memory.colUpdated'), value: formatDateTime(locale, modal.record.updatedUtc) },
                { label: t('memory.content'), value: modal.record.content, block: true },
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
          title={t('confirm.deleteTitle', { name: modal.record.name })}
          body={t('memory.deleteBody', { name: modal.record.name })}
          confirmLabel={t('common.delete')}
          danger
          onClose={modal.close}
          onConfirm={async () => {
            await mux.memory.deleteMemory(modal.record!.id, { scope: modal.record!.scope });
            toast.success(t('common.deleted'));
            void list.reload();
          }}
        />
      ) : null}
    </div>
  );
}

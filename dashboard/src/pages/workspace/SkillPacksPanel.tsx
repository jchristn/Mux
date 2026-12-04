import { useTranslation } from 'react-i18next';
import { api, skillPacksApi, type SkillPackDto } from '../../api';
import { StatePill } from '../../components/Badges';
import { DataTable, EmptyState, type Column } from '../../components/DataTable';
import { JsonViewerModal } from '../../components/JsonViewerModal';
import { useLiveReload } from '../../hooks/useLiveReload';
import { useRecordModals } from '../../hooks/useRecordModals';
import { useServerTable } from '../../hooks/useServerTable';
import { SkillPackModal } from './SkillPackModal';

/** The built-in skill packs: how much of each is installed, and a dialog to install or remove its skills. */
export function SkillPacksPanel() {
  const { t } = useTranslation();
  const list = useServerTable<SkillPackDto>('skillPacks', ['q'], (query) => skillPacksApi.list(api, query), { prefix: 'pk' });
  const modal = useRecordModals<SkillPackDto>();
  useLiveReload(['skills'], () => void list.reload());

  const installed = (p: SkillPackDto) => {
    const label = t('skills.packInstalled', { installed: p.installedCount, total: p.skillCount });
    const tone = p.installedCount === 0 ? 'neutral' : p.installedCount === p.skillCount ? 'success' : 'info';
    return <StatePill tone={tone} label={label} />;
  };

  const columns: Column<SkillPackDto>[] = [
    {
      id: 'title',
      header: t('skills.colPack'),
      pinned: true,
      sortKey: 'title',
      render: (p) => (
        <span className="cell-stack">
          <span className="cell-title">{p.title}</span>
          <span className="muted small mono">{p.id}</span>
        </span>
      ),
    },
    { id: 'description', header: t('skills.colDescription'), render: (p) => <span className="ws-clamp">{p.description}</span> },
    { id: 'category', header: t('skills.colCategory'), sortKey: 'category', render: (p) => <span className="chip">{p.category}</span> },
    { id: 'installed', header: t('skills.colInstalled'), render: installed },
    { id: 'license', header: t('skills.colLicense'), defaultHidden: true, render: (p) => p.license },
    { id: 'source', header: t('skills.colSource'), hideBelow: 'lg', defaultHidden: true, render: (p) => <span className="mono truncate">{p.source}</span> },
  ];

  return (
    <>
      <DataTable
        tableId="skillPacks"
        columns={columns}
        rows={list.data?.items ?? []}
        rowKey={(p) => p.id}
        loading={list.loading}
        error={list.error}
        onRetry={list.reload}
        onRefresh={list.reload}
        paging={list.paging}
        onRowClick={(p) => modal.open('view', p)}
        rowActions={(p) => modal.actions(p, { readOnly: true, noDuplicate: true })}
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
        empty={list.table.filtered ? t('table.noMatches') : <EmptyState icon="layers" title={t('skills.packsEmpty')} body={t('skills.packsEmptyBody')} />}
      />
      {modal.mode === 'view' && modal.record ? (
        <SkillPackModal packId={modal.record.id} onClose={modal.close} onChanged={() => void list.reload()} />
      ) : null}
      {modal.mode === 'json' && modal.record ? (
        <JsonViewerModal title={modal.record.title} value={modal.record} onClose={modal.close} />
      ) : null}
    </>
  );
}

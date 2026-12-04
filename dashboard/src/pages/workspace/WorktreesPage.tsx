import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { mux, type WorktreeDto } from '../../api';
import { StatePill } from '../../components/Badges';
import { ConfirmModal } from '../../components/ConfirmModal';
import { CopyButton } from '../../components/CopyButton';
import { DataTable, EmptyState, type Column } from '../../components/DataTable';
import { DetailModal } from '../../components/DetailModal';
import { CheckboxField } from '../../components/Fields';
import { Icon } from '../../components/Icon';
import { JsonViewerModal } from '../../components/JsonViewerModal';
import { PageHeader } from '../../components/PageHeader';
import { usePageTitle } from '../../context/PageTitleContext';
import { useToast } from '../../context/ToastContext';
import { useRecordModals } from '../../hooks/useRecordModals';
import { useServerTable } from '../../hooks/useServerTable';
import { useLocale } from '../../i18n/runtime';
import { formatDateTime, formatNumber, formatRelativeTime } from '../../lib/format';

/** Git worktrees mux created for subagents and jobs: inspect, remove, and prune the ones whose folder is gone. */
export function WorktreesPage() {
  const { t } = useTranslation();
  const locale = useLocale();
  const toast = useToast();
  usePageTitle(t('worktrees.title'));
  const list = useServerTable<WorktreeDto>('worktrees', ['q'], (query) => mux.worktrees.listWorktrees(query));
  const modal = useRecordModals<WorktreeDto>();
  const [pruning, setPruning] = useState(false);
  const [force, setForce] = useState(false);
  const [keepBranch, setKeepBranch] = useState(false);

  const state = (w: WorktreeDto) =>
    !w.exists ? (
      <StatePill tone="warning" label={t('worktrees.missing')} title={t('worktrees.missingHint')} />
    ) : w.dirty ? (
      <StatePill tone="info" label={t('worktrees.dirty')} title={t('worktrees.dirtyHint')} />
    ) : (
      <StatePill tone="success" label={t('worktrees.clean')} />
    );
  const ahead = (w: WorktreeDto) => (w.commitsAhead < 0 ? t('common.unknown') : formatNumber(locale, w.commitsAhead));

  const columns: Column<WorktreeDto>[] = [
    { id: 'name', header: t('worktrees.colName'), pinned: true, sortKey: 'name', render: (w) => <span className="cell-title mono">{w.name}</span> },
    { id: 'branch', header: t('worktrees.colBranch'), render: (w) => <span className="mono truncate">{w.branch}</span> },
    { id: 'kind', header: t('worktrees.colKind'), sortKey: 'kind', render: (w) => w.kind },
    { id: 'state', header: t('worktrees.colState'), render: state },
    { id: 'ahead', header: t('worktrees.colAhead'), className: 'num', render: ahead },
    {
      id: 'created',
      header: t('worktrees.colCreated'),
      sortKey: 'createdUtc',
      render: (w) =>
        w.createdUtc ? <span title={formatDateTime(locale, w.createdUtc)}>{formatRelativeTime(locale, w.createdUtc)}</span> : null,
    },
    { id: 'path', header: t('worktrees.colPath'), hideBelow: 'lg', defaultHidden: true, render: (w) => <span className="mono truncate">{w.path}</span> },
  ];

  const prune = async () => {
    setPruning(true);
    try {
      const result = await mux.worktrees.pruneWorktrees();
      toast.success(t('worktrees.pruned', { count: result.count }));
      void list.reload();
    } catch (err) {
      toast.error(err);
    } finally {
      setPruning(false);
    }
  };

  const openDelete = (w: WorktreeDto) => {
    setForce(false);
    setKeepBranch(false);
    modal.open('delete', w);
  };

  return (
    <div className="page">
      <PageHeader
        title={t('worktrees.title')}
        subtitle={t('worktrees.subtitle')}
        actions={
          <button type="button" className="btn" onClick={prune} disabled={pruning} title={t('worktrees.pruneHint')}>
            <Icon name="trash" size={16} />
            {t('worktrees.prune')}
          </button>
        }
      />
      <DataTable
        tableId="worktrees"
        columns={columns}
        rows={list.data?.items ?? []}
        rowKey={(w) => w.name}
        loading={list.loading}
        error={list.error}
        onRetry={list.reload}
        onRefresh={list.reload}
        paging={list.paging}
        onRowClick={(w) => modal.open('view', w)}
        rowActions={(w) =>
          modal.actions(w, {
            readOnly: true,
            noDuplicate: true,
            extra: [{ label: t('common.delete'), icon: 'trash', danger: true, separatorBefore: true, onSelect: () => openDelete(w) }],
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
        empty={list.table.filtered ? t('table.noMatches') : <EmptyState icon="branch" title={t('worktrees.empty')} body={t('worktrees.emptyBody')} />}
      />

      {modal.mode === 'view' && modal.record ? (
        <DetailModal
          title={modal.record.name}
          json={modal.record}
          onClose={modal.close}
          sections={[
            {
              rows: [
                {
                  label: t('worktrees.colPath'),
                  value: (
                    <span className="ws-inline">
                      <span className="mono">{modal.record.path}</span>
                      <CopyButton value={modal.record.path} label={t('worktrees.colPath')} />
                    </span>
                  ),
                },
                { label: t('worktrees.colBranch'), value: modal.record.branch, mono: true },
                { label: t('worktrees.colKind'), value: modal.record.kind },
                { label: t('worktrees.colState'), value: state(modal.record) },
                { label: t('worktrees.head'), value: modal.record.head, mono: true },
                { label: t('worktrees.baseCommit'), value: modal.record.baseCommit, mono: true },
                { label: t('worktrees.colAhead'), value: ahead(modal.record) },
                { label: t('worktrees.colCreated'), value: modal.record.createdUtc ? formatDateTime(locale, modal.record.createdUtc) : null },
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
          body={t('worktrees.deleteBody')}
          confirmLabel={t('common.delete')}
          danger
          onClose={modal.close}
          onConfirm={async () => {
            await mux.worktrees.removeWorktree(modal.record!.name, { force: force || undefined, keepBranch: keepBranch || undefined });
            toast.success(t('common.deleted'));
            void list.reload();
          }}
        >
          <CheckboxField id="wt-force" label={t('worktrees.force')} hint={t('worktrees.forceHint')} checked={force} onChange={setForce} />
          <CheckboxField id="wt-keep" label={t('worktrees.keepBranch')} hint={t('worktrees.keepBranchHint')} checked={keepBranch} onChange={setKeepBranch} />
        </ConfirmModal>
      ) : null}
    </div>
  );
}

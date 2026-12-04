import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { mux, type ProcessDto } from '../../api';
import { StatePill } from '../../components/Badges';
import { ConfirmModal } from '../../components/ConfirmModal';
import { DataTable, EmptyState, type Column } from '../../components/DataTable';
import { Icon } from '../../components/Icon';
import { JsonViewerModal } from '../../components/JsonViewerModal';
import { PageHeader } from '../../components/PageHeader';
import { usePageTitle } from '../../context/PageTitleContext';
import { useToast } from '../../context/ToastContext';
import { useRecordModals } from '../../hooks/useRecordModals';
import { useServerTable } from '../../hooks/useServerTable';
import { useLocale } from '../../i18n/runtime';
import { formatDateTime, formatRelativeTime } from '../../lib/format';
import { ProcessOutputModal } from './ProcessOutputModal';

/** How often the list refreshes while a process runs (the server sends no event for process output). */
const POLL_MS = 5000;

/** Background processes started by mux's tools: watch output, stop one or all, clear the exited ones. */
export function ProcessesPage() {
  const { t } = useTranslation();
  const locale = useLocale();
  const toast = useToast();
  usePageTitle(t('processes.title'));
  const list = useServerTable<ProcessDto>('processes', ['q', 'running'], (query) => mux.runs.listProcesses(query));
  const modal = useRecordModals<ProcessDto>();
  const [confirm, setConfirm] = useState<'stopAll' | 'clear' | null>(null);
  const rows = list.data?.items ?? [];
  const anyRunning = rows.some((p) => p.running);
  const { reload } = list;

  useEffect(() => {
    if (!anyRunning || modal.mode) return;
    const timer = setInterval(() => {
      if (document.visibilityState === 'visible') void reload();
    }, POLL_MS);
    return () => clearInterval(timer);
  }, [anyRunning, modal.mode, reload]);

  const stop = async (p: ProcessDto) => {
    try {
      await mux.runs.stopProcess(p.id);
      toast.success(t('processes.stopped', { name: p.name }));
      void list.reload();
    } catch (err) {
      toast.error(err);
    }
  };

  const stateOf = (p: ProcessDto) =>
    p.running ? (
      <StatePill tone="success" label={t('processes.running')} />
    ) : p.stoppedByUser ? (
      <StatePill tone="neutral" label={t('processes.stoppedByUser')} />
    ) : (
      <StatePill
        tone={p.exitCode === 0 ? 'neutral' : 'danger'}
        label={t('processes.exited', { code: p.exitCode ?? '-' })}
      />
    );

  const columns: Column<ProcessDto>[] = [
    { id: 'name', header: t('processes.colName'), pinned: true, sortKey: 'name', render: (p) => <span className="cell-title">{p.name}</span> },
    { id: 'command', header: t('processes.colCommand'), render: (p) => <span className="mono truncate">{p.command}</span> },
    { id: 'state', header: t('processes.colState'), render: stateOf },
    { id: 'pid', header: t('processes.colPid'), className: 'num', defaultHidden: true, render: (p) => <span className="mono">{p.processId}</span> },
    {
      id: 'started',
      header: t('processes.colStarted'),
      sortKey: 'startedUtc',
      render: (p) => <span title={formatDateTime(locale, p.startedUtc)}>{formatRelativeTime(locale, p.startedUtc)}</span>,
    },
    {
      id: 'output',
      header: t('processes.colOutput'),
      className: 'num',
      render: (p) => t('processes.chars', { count: p.outputChars }),
    },
    { id: 'directory', header: t('processes.colDirectory'), hideBelow: 'lg', defaultHidden: true, render: (p) => <span className="mono truncate">{p.workingDirectory}</span> },
    { id: 'id', header: t('common.id'), defaultHidden: true, render: (p) => <span className="mono">{p.id}</span> },
  ];

  return (
    <div className="page">
      <PageHeader
        title={t('processes.title')}
        subtitle={t('processes.subtitle')}
        actions={
          <>
            <button type="button" className="btn" onClick={() => setConfirm('clear')}>
              <Icon name="trash" size={16} />
              {t('processes.clearExited')}
            </button>
            <button type="button" className="btn btn-danger" onClick={() => setConfirm('stopAll')} disabled={!anyRunning}>
              <Icon name="stop" size={16} />
              {t('processes.stopAll')}
            </button>
          </>
        }
      />
      <DataTable
        tableId="processes"
        columns={columns}
        rows={rows}
        rowKey={(p) => p.id}
        loading={list.loading && !list.data}
        error={list.error}
        onRetry={list.reload}
        onRefresh={list.reload}
        paging={list.paging}
        onRowClick={(p) => modal.open('view', p)}
        rowActions={(p) =>
          modal.actions(p, {
            readOnly: true,
            noDuplicate: true,
            extra: p.running
              ? [{ label: t('processes.stop'), icon: 'stop', danger: true, separatorBefore: true, onSelect: () => void stop(p) }]
              : [],
          })
        }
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
              aria-label={t('processes.colState')}
              value={list.table.filters.running}
              onChange={(e) => list.table.setFilter('running', e.target.value)}
            >
              <option value="">{t('processes.allStates')}</option>
              <option value="true">{t('processes.running')}</option>
              <option value="false">{t('processes.exitedFilter')}</option>
            </select>
          </>
        }
        empty={list.table.filtered ? t('table.noMatches') : <EmptyState icon="cpu" title={t('processes.empty')} body={t('processes.emptyBody')} />}
      />

      {modal.mode === 'view' && modal.record ? (
        <ProcessOutputModal process={modal.record} onClose={modal.close} onStopped={() => void list.reload()} />
      ) : null}
      {modal.mode === 'json' && modal.record ? (
        <JsonViewerModal title={modal.record.name} value={modal.record} onClose={modal.close} />
      ) : null}
      {confirm === 'stopAll' ? (
        <ConfirmModal
          title={t('processes.stopAllTitle')}
          body={t('processes.stopAllBody')}
          confirmLabel={t('processes.stopAll')}
          danger
          onClose={() => setConfirm(null)}
          onConfirm={async () => {
            const result = await mux.runs.stopAllProcesses();
            toast.success(t('processes.stoppedCount', { count: result.stoppedCount }));
            void list.reload();
          }}
        />
      ) : null}
      {confirm === 'clear' ? (
        <ConfirmModal
          title={t('processes.clearTitle')}
          body={t('processes.clearBody')}
          confirmLabel={t('processes.clearExited')}
          onClose={() => setConfirm(null)}
          onConfirm={async () => {
            const result = await mux.runs.clearProcesses({ state: 'exited' });
            toast.success(t('processes.cleared', { count: result.deletedCount }));
            void list.reload();
          }}
        />
      ) : null}
    </div>
  );
}

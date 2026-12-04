import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { api, sessionsApi, type SessionSummaryDto } from '../../api';
import { ConfirmModal } from '../../components/ConfirmModal';
import { CopyableId } from '../../components/CopyButton';
import { DataTable, EmptyState, type Column } from '../../components/DataTable';
import { Icon } from '../../components/Icon';
import { JsonViewerModal } from '../../components/JsonViewerModal';
import { PageHeader } from '../../components/PageHeader';
import { usePageTitle } from '../../context/PageTitleContext';
import { useToast } from '../../context/ToastContext';
import { useLiveReload } from '../../hooks/useLiveReload';
import { useRecordModals } from '../../hooks/useRecordModals';
import { useServerTable } from '../../hooks/useServerTable';
import { useLocale } from '../../i18n/runtime';
import { downloadText } from '../../lib/download';
import { formatDateTime, formatNumber, formatRelativeTime } from '../../lib/format';
import { SessionEditModal } from './SessionEditModal';
import { SessionViewModal } from './SessionViewModal';

/** Saved conversations from every surface: view, rename, label, export, open in chat, delete. */
export function SessionsPage() {
  const { t } = useTranslation();
  const locale = useLocale();
  const toast = useToast();
  const navigate = useNavigate();
  usePageTitle(t('sessions.title'));
  const list = useServerTable<SessionSummaryDto>('sessions', ['q', 'label', 'tag'], (query) => sessionsApi.list(api, query));
  const modal = useRecordModals<SessionSummaryDto>();
  const [bulk, setBulk] = useState<{ rows: SessionSummaryDto[]; clear: () => void } | null>(null);
  useLiveReload(['sessions'], () => void list.reload());

  const openInChat = (s: SessionSummaryDto) => navigate('/chat?session=' + encodeURIComponent(s.id));

  const exportAs = async (s: SessionSummaryDto, format: 'md' | 'html') => {
    try {
      const text = await sessionsApi.exportText(api, s.id, format);
      downloadText(s.id + '.' + format, text, format === 'html' ? 'text/html' : 'text/markdown');
    } catch (err) {
      toast.error(err);
    }
  };

  const columns: Column<SessionSummaryDto>[] = [
    {
      id: 'title',
      header: t('sessions.colTitle'),
      pinned: true,
      sortKey: 'title',
      render: (s) => <span className="cell-title truncate">{s.title || s.id}</span>,
    },
    {
      id: 'model',
      header: t('sessions.colModel'),
      render: (s) => (
        <span className="cell-stack">
          <span className="mono">{s.model}</span>
          {s.endpointName ? <span className="muted small">{s.endpointName}</span> : null}
        </span>
      ),
    },
    {
      id: 'labels',
      header: t('sessions.colLabels'),
      render: (s) =>
        (s.labels?.length ?? 0) + (s.tags?.length ?? 0) > 0 ? (
          <span className="chips">
            {(s.labels ?? []).map((l) => (
              <span key={'l' + l} className="chip">
                {l}
              </span>
            ))}
            {(s.tags ?? []).map((tag) => (
              <span key={'t' + tag.key} className="chip">
                {tag.key + ': ' + tag.value}
              </span>
            ))}
          </span>
        ) : null,
    },
    {
      id: 'messages',
      header: t('sessions.colMessages'),
      className: 'num',
      sortKey: 'messageCount',
      render: (s) => formatNumber(locale, s.messageCount),
    },
    {
      id: 'directory',
      header: t('sessions.colDirectory'),
      hideBelow: 'lg',
      defaultHidden: true,
      render: (s) => <span className="mono truncate">{s.workingDirectory}</span>,
    },
    {
      id: 'updated',
      header: t('sessions.colUpdated'),
      sortKey: 'updatedUtc',
      render: (s) => <span title={formatDateTime(locale, s.updatedUtc)}>{formatRelativeTime(locale, s.updatedUtc)}</span>,
    },
    {
      id: 'created',
      header: t('sessions.colCreated'),
      sortKey: 'createdUtc',
      defaultHidden: true,
      render: (s) => formatDateTime(locale, s.createdUtc),
    },
    { id: 'id', header: t('common.id'), defaultHidden: true, render: (s) => <CopyableId value={s.id} /> },
  ];

  const filters = list.table.filters;
  return (
    <div className="page">
      <PageHeader title={t('sessions.title')} subtitle={t('sessions.subtitle')} />
      <DataTable
        tableId="sessions"
        columns={columns}
        rows={list.data?.items ?? []}
        rowKey={(s) => s.id}
        loading={list.loading}
        error={list.error}
        onRetry={list.reload}
        onRefresh={list.reload}
        paging={list.paging}
        onRowClick={(s) => modal.open('view', s)}
        selectable
        bulkActions={(rows, clear) => (
          <button type="button" className="btn btn-danger btn-sm" onClick={() => setBulk({ rows, clear })}>
            <Icon name="trash" size={14} />
            {t('table.deleteSelected')}
          </button>
        )}
        rowActions={(s) =>
          modal.actions(s, {
            noDuplicate: true,
            extra: [
              { label: t('sessions.openInChat'), icon: 'messages', onSelect: () => openInChat(s) },
              { label: t('sessions.exportMarkdown'), icon: 'download', onSelect: () => void exportAs(s, 'md') },
              { label: t('sessions.exportHtml'), icon: 'download', onSelect: () => void exportAs(s, 'html') },
            ],
          })
        }
        filters={
          <>
            <input
              className="input"
              type="search"
              aria-label={t('common.filterLabel')}
              placeholder={t('common.filterPlaceholder')}
              value={filters.q}
              onChange={(e) => list.table.setFilter('q', e.target.value)}
            />
            <input
              className="input ws-filter-narrow"
              type="search"
              aria-label={t('sessions.filterLabel')}
              placeholder={t('sessions.filterLabel')}
              value={filters.label}
              onChange={(e) => list.table.setFilter('label', e.target.value)}
            />
            <input
              className="input ws-filter-narrow"
              type="search"
              aria-label={t('sessions.filterTag')}
              placeholder={t('sessions.filterTagPlaceholder')}
              value={filters.tag}
              onChange={(e) => list.table.setFilter('tag', e.target.value)}
            />
          </>
        }
        empty={
          list.table.filtered ? (
            t('table.noMatches')
          ) : (
            <EmptyState
              icon="messages"
              title={t('sessions.empty')}
              body={t('sessions.emptyBody')}
              action={
                <button type="button" className="btn btn-primary" onClick={() => navigate('/chat')}>
                  <Icon name="messages" size={16} />
                  {t('sessions.startChat')}
                </button>
              }
            />
          )
        }
      />

      {modal.mode === 'view' && modal.record ? (
        <SessionViewModal
          session={modal.record}
          onClose={modal.close}
          onEdit={() => modal.open('edit', modal.record)}
          onOpenInChat={() => openInChat(modal.record!)}
          onExport={(format) => void exportAs(modal.record!, format)}
        />
      ) : null}
      {modal.mode === 'edit' && modal.record ? (
        <SessionEditModal
          session={modal.record}
          onClose={modal.close}
          onSaved={() => {
            modal.close();
            void list.reload();
          }}
        />
      ) : null}
      {modal.mode === 'json' && modal.record ? (
        <JsonViewerModal title={modal.record.title || modal.record.id} value={modal.record} onClose={modal.close} />
      ) : null}
      {modal.mode === 'delete' && modal.record ? (
        <ConfirmModal
          title={t('confirm.deleteTitle', { name: modal.record.title || modal.record.id })}
          body={t('sessions.deleteBody')}
          confirmLabel={t('common.delete')}
          danger
          onClose={modal.close}
          onConfirm={async () => {
            await sessionsApi.remove(api, modal.record!.id);
            toast.success(t('common.deleted'));
            void list.reload();
          }}
        />
      ) : null}
      {bulk ? (
        <ConfirmModal
          title={t('confirm.deleteSelectedTitle', { count: bulk.rows.length })}
          body={t('sessions.deleteBody')}
          confirmLabel={t('common.delete')}
          danger
          onClose={() => setBulk(null)}
          onConfirm={async () => {
            const result = await sessionsApi.removeMany(
              api,
              bulk.rows.map((s) => s.id),
            );
            const missed = bulk.rows.length - result.deletedCount;
            if (missed > 0) toast.error(t('table.bulkPartial', { count: missed }));
            else toast.success(t('table.bulkDone', { count: result.deletedCount }));
            bulk.clear();
            void list.reload();
          }}
        />
      ) : null}
    </div>
  );
}

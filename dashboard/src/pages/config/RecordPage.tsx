import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { ConfirmModal } from '../../components/ConfirmModal';
import { DataTable, EmptyState, type Column } from '../../components/DataTable';
import { DetailModal, type DetailSection } from '../../components/DetailModal';
import { Icon } from '../../components/Icon';
import { JsonViewerModal } from '../../components/JsonViewerModal';
import type { MenuItem } from '../../components/ActionMenu';
import { PageHeader } from '../../components/PageHeader';
import { usePageTitle } from '../../context/PageTitleContext';
import { useToast } from '../../context/ToastContext';
import { useLiveReload } from '../../hooks/useLiveReload';
import { useRecordModals, type RecordModalState } from '../../hooks/useRecordModals';
import { useServerTable, type ServerTable } from '../../hooks/useServerTable';
import type { Page, PageQuery } from '../../types';

/** What a Configure record page plugs into the shared list, inspector, and dialogs. */
export interface RecordPageProps<T extends { id?: string | null; name: string }> {
  /** Table id (URL state and column preferences). */
  tableId: string;
  title: string;
  subtitle: string;
  /** The `config_changed` section that reloads the list. */
  liveSection: string;
  columns: Column<T>[];
  fetchPage: (query: PageQuery & Record<string, unknown>) => Promise<Page<T>>;
  remove: (id: string) => Promise<unknown>;
  /** Extra filters after the search box; their names must be listed in `filterNames`. */
  filterNames?: string[];
  filters?: (list: ServerTable<T>) => ReactNode;
  addLabel: string;
  emptyIcon: string;
  emptyTitle: string;
  emptyBody: string;
  deleteTitle: (record: T) => string;
  deleteBody: (record: T) => string;
  /** The inspector's sections. */
  detail: (record: T) => DetailSection[];
  /** The create, edit, or duplicate form. `source` is null for a new record, the row for edit and duplicate. */
  form: (props: { mode: 'create' | 'edit'; source: T | null; rows: T[]; onClose: () => void; onSaved: () => void }) => ReactNode;
  /** Product-specific row actions placed before Delete. */
  extraActions?: (record: T, list: ServerTable<T>) => MenuItem[];
  /** Content above the table (notices, an active-record banner). */
  header?: (list: ServerTable<T>) => ReactNode;
  /** Extra header buttons. */
  actions?: ReactNode;
  /** The inspector and JSON viewer title; defaults to the record's name. */
  recordTitle?: (record: T) => string;
  /** Render without the page header (when embedded in a tab). */
  embedded?: boolean;
  /** URL parameter prefix when two tables share a page. */
  prefix?: string;
}

/**
 * The standard Configure page: a server-paged table with search, sort, column chooser, and the row menu (View, Edit,
 * View JSON, Duplicate, extras, Delete), plus the inspector, the form, the JSON viewer, and the delete confirmation.
 */
export function RecordPage<T extends { id?: string | null; name: string }>(props: RecordPageProps<T>) {
  const { t } = useTranslation();
  const toast = useToast();
  usePageTitle(props.title);
  const list = useServerTable<T>(props.tableId, ['q', ...(props.filterNames ?? [])], props.fetchPage, { prefix: props.prefix });
  const modal: RecordModalState<T> = useRecordModals<T>();
  useLiveReload([props.liveSection], () => void list.reload());
  const rows = list.data?.items ?? [];
  const titleOf = (r: T) => (props.recordTitle ? props.recordTitle(r) : r.name);
  const saved = () => {
    modal.close();
    void list.reload();
  };

  return (
    <div className={props.embedded ? 'record-page' : 'page'}>
      {props.embedded ? null : <PageHeader title={props.title} subtitle={props.subtitle} actions={props.actions} />}
      {props.header ? props.header(list) : null}
      <DataTable
        tableId={props.tableId}
        caption={props.title}
        columns={props.columns}
        rows={rows}
        rowKey={(r) => r.id ?? r.name}
        loading={list.loading}
        error={list.error}
        onRetry={list.reload}
        onRefresh={list.reload}
        paging={list.paging}
        addLabel={props.addLabel}
        onAdd={() => modal.open('create')}
        onRowClick={(r) => modal.open('view', r)}
        rowActions={(r) => modal.actions(r, { extra: props.extraActions ? props.extraActions(r, list) : undefined })}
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
            {props.filters ? props.filters(list) : null}
          </>
        }
        empty={
          list.table.filtered ? (
            t('table.noMatches')
          ) : (
            <EmptyState
              icon={props.emptyIcon}
              title={props.emptyTitle}
              body={props.emptyBody}
              action={
                <button type="button" className="btn btn-primary" onClick={() => modal.open('create')}>
                  <Icon name="plus" size={16} />
                  {props.addLabel}
                </button>
              }
            />
          )
        }
      />

      {(modal.mode === 'create' || modal.mode === 'edit') &&
        props.form({ mode: modal.mode, source: modal.record, rows, onClose: modal.close, onSaved: saved })}
      {modal.mode === 'view' && modal.record ? (
        <DetailModal
          title={titleOf(modal.record)}
          id={modal.record.id}
          json={modal.record}
          sections={props.detail(modal.record)}
          onClose={modal.close}
          onEdit={() => modal.open('edit', modal.record)}
        />
      ) : null}
      {modal.mode === 'json' && modal.record ? (
        <JsonViewerModal title={titleOf(modal.record)} value={modal.record} onClose={modal.close} />
      ) : null}
      {modal.mode === 'delete' && modal.record ? (
        <ConfirmModal
          title={props.deleteTitle(modal.record)}
          body={props.deleteBody(modal.record)}
          confirmLabel={t('common.delete')}
          danger
          onClose={modal.close}
          onConfirm={async () => {
            await props.remove(modal.record!.id!);
            toast.success(t('common.deleted'));
            void list.reload();
          }}
        />
      ) : null}
    </div>
  );
}


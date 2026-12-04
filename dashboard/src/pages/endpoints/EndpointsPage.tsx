import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { mux, type EndpointDto } from '../../api';
import { StatePill } from '../../components/Badges';
import { ConfirmModal } from '../../components/ConfirmModal';
import { CopyableId } from '../../components/CopyButton';
import { DataTable, EmptyState, type Column } from '../../components/DataTable';
import { DetailModal } from '../../components/DetailModal';
import { TextField } from '../../components/Fields';
import { FormModal } from '../../components/FormModal';
import { Icon } from '../../components/Icon';
import { JsonViewerModal } from '../../components/JsonViewerModal';
import { PageHeader } from '../../components/PageHeader';
import { usePageTitle } from '../../context/PageTitleContext';
import { useToast } from '../../context/ToastContext';
import { useLiveReload } from '../../hooks/useLiveReload';
import { useRecordModals } from '../../hooks/useRecordModals';
import { useServerTable } from '../../hooks/useServerTable';
import { useLocale } from '../../i18n/runtime';
import { downloadJson } from '../../lib/download';
import { errorText } from '../../lib/errors';
import { formatNumber } from '../../lib/format';
import { ADAPTERS } from './endpointModel';
import { EndpointFormModal } from './EndpointFormModal';
import { ModelsModal } from './ModelsModal';

/** The model endpoints on this machine: add, edit, duplicate, rename, make default, warm, list models, delete. */
export function EndpointsPage() {
  const { t } = useTranslation();
  const locale = useLocale();
  const toast = useToast();
  usePageTitle(t('endpoints.title'));
  const list = useServerTable<EndpointDto>('endpoints', ['q', 'adapterType'], (query) => mux.endpoints.listEndpoints(query));
  const modal = useRecordModals<EndpointDto>();
  const [renaming, setRenaming] = useState<EndpointDto | null>(null);
  const [modelsFor, setModelsFor] = useState<EndpointDto | null>(null);
  useLiveReload(['endpoints'], () => void list.reload());

  const makeDefault = async (e: EndpointDto) => {
    try {
      await mux.endpoints.setDefaultEndpoint(e.id!);
      toast.success(t('endpoints.madeDefault', { name: e.name }));
      void list.reload();
    } catch (err) {
      toast.error(err);
    }
  };

  const warm = async (e: EndpointDto) => {
    try {
      const reply = await mux.endpoints.loadEndpointModel(e.id!);
      if (reply.ok) toast.success(t('endpoints.warmed', { name: e.name }));
      else toast.error(t('endpoints.warmFailed', { name: e.name, error: reply.error ?? '' }));
    } catch (err) {
      const text = errorText(err);
      toast.error(t('endpoints.warmFailed', { name: e.name, error: t(text.key, text.values) }));
    }
  };

  const exportMasked = async () => {
    try {
      downloadJson('endpoints.json', await mux.endpoints.exportEndpoints());
    } catch (err) {
      toast.error(err);
    }
  };

  const columns: Column<EndpointDto>[] = [
    {
      id: 'name',
      header: t('endpoints.colName'),
      pinned: true,
      sortKey: 'name',
      render: (e) => (
        <span className="cell-title">
          {e.name}
          {e.isDefault ? <StatePill tone="accent" label={t('endpoints.default')} /> : null}
        </span>
      ),
    },
    { id: 'adapter', header: t('endpoints.colAdapter'), sortKey: 'adapterType', render: (e) => <span className="mono">{e.adapterType}</span> },
    { id: 'model', header: t('endpoints.colModel'), sortKey: 'model', className: 'mono', render: (e) => e.model },
    { id: 'baseUrl', header: t('endpoints.colBaseUrl'), className: 'mono', hideBelow: 'lg', render: (e) => <span className="truncate">{e.baseUrl}</span> },
    {
      id: 'key',
      header: t('endpoints.colKey'),
      render: (e) => (
        <StatePill tone={e.apiKeySet ? 'success' : 'neutral'} label={e.apiKeySet ? t('endpoints.keySet') : t('endpoints.keyNotSet')} />
      ),
    },
    {
      id: 'context',
      header: t('endpoints.colContext'),
      className: 'num',
      defaultHidden: true,
      render: (e) => formatNumber(locale, e.contextWindow),
    },
    {
      id: 'sync',
      header: t('endpoints.colSync'),
      render: (e) =>
        e.syncExclude ? (
          <StatePill tone="neutral" label={t('endpoints.thisMachineOnly')} />
        ) : (
          <span className="muted small">{t('endpoints.syncEligible')}</span>
        ),
    },
    { id: 'id', header: t('endpoints.colId'), defaultHidden: true, render: (e) => (e.id ? <CopyableId value={e.id} /> : null) },
  ];

  const rows = list.data?.items ?? [];
  return (
    <div className="page">
      <PageHeader
        title={t('endpoints.title')}
        subtitle={t('endpoints.subtitle')}
        actions={
          <button type="button" className="btn" onClick={exportMasked} title={t('endpoints.exportHint')}>
            <Icon name="download" size={16} />
            {t('endpoints.export')}
          </button>
        }
      />
      <DataTable
        tableId="endpoints"
        columns={columns}
        rows={rows}
        rowKey={(e) => e.id ?? e.name}
        loading={list.loading}
        error={list.error}
        onRetry={list.reload}
        onRefresh={list.reload}
        paging={list.paging}
        addLabel={t('endpoints.add')}
        onAdd={() => modal.open('create')}
        onRowClick={(e) => modal.open('edit', e)}
        rowActions={(e) =>
          modal.actions(e, {
            extra: [
              { label: t('endpoints.makeDefault'), icon: 'star', disabled: e.isDefault, onSelect: () => void makeDefault(e) },
              { label: t('endpoints.warm'), icon: 'play', onSelect: () => void warm(e) },
              { label: t('endpoints.listModels'), icon: 'list', onSelect: () => setModelsFor(e) },
              { label: t('endpoints.rename'), icon: 'edit', onSelect: () => setRenaming(e) },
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
              value={list.table.filters.q}
              onChange={(e) => list.table.setFilter('q', e.target.value)}
            />
            <select
              className="select select-sm"
              aria-label={t('endpoints.filterAdapter')}
              value={list.table.filters.adapterType}
              onChange={(e) => list.table.setFilter('adapterType', e.target.value)}
            >
              <option value="">{t('endpoints.filterAdapter')}</option>
              {ADAPTERS.map((a) => (
                <option key={a} value={a}>
                  {a}
                </option>
              ))}
            </select>
          </>
        }
        empty={
          list.table.filtered ? (
            t('table.noMatches')
          ) : (
            <EmptyState
              icon="plug"
              title={t('endpoints.empty')}
              body={t('endpoints.emptyBody')}
              action={
                <button type="button" className="btn btn-primary" onClick={() => modal.open('create')}>
                  <Icon name="plus" size={16} />
                  {t('endpoints.add')}
                </button>
              }
            />
          )
        }
      />

      {modal.mode === 'create' || modal.mode === 'edit' ? (
        <EndpointFormModal
          source={modal.record}
          mode={modal.mode}
          makeDefault={rows.length === 0}
          onClose={modal.close}
          onSaved={() => {
            modal.close();
            void list.reload();
          }}
        />
      ) : null}
      {modal.mode === 'view' && modal.record ? (
        <EndpointDetail endpoint={modal.record} onClose={modal.close} onEdit={() => modal.open('edit', modal.record)} />
      ) : null}
      {modal.mode === 'json' && modal.record ? (
        <JsonViewerModal title={modal.record.name} value={modal.record} onClose={modal.close} />
      ) : null}
      {modal.mode === 'delete' && modal.record ? (
        <ConfirmModal
          title={t('endpoints.deleteTitle', { name: modal.record.name })}
          body={t('endpoints.deleteBody', { name: modal.record.name })}
          confirmLabel={t('common.delete')}
          danger
          onClose={modal.close}
          onConfirm={async () => {
            await mux.endpoints.deleteEndpoint(modal.record!.id!);
            toast.success(t('common.deleted'));
            void list.reload();
          }}
        />
      ) : null}
      {renaming ? (
        <RenameModal
          endpoint={renaming}
          onClose={() => setRenaming(null)}
          onDone={() => {
            setRenaming(null);
            void list.reload();
          }}
        />
      ) : null}
      {modelsFor ? (
        <ModelsModal endpoint={modelsFor} onClose={() => setModelsFor(null)} onImported={() => void list.reload()} />
      ) : null}
    </div>
  );
}

function EndpointDetail({ endpoint: e, onClose, onEdit }: { endpoint: EndpointDto; onClose: () => void; onEdit: () => void }) {
  const { t } = useTranslation();
  const yes = (v: boolean) => (v ? t('common.yes') : t('common.no'));
  return (
    <DetailModal
      title={e.name}
      id={e.id}
      onClose={onClose}
      onEdit={onEdit}
      json={e}
      sections={[
        {
          title: t('endpoints.detailConnection'),
          rows: [
            { label: t('endpoints.adapter'), value: e.adapterType, mono: true },
            { label: t('endpoints.baseUrl'), value: e.baseUrl, mono: true },
            { label: t('endpoints.model'), value: e.model, mono: true },
            { label: t('endpoints.isDefault'), value: yes(e.isDefault) },
            { label: t('endpoints.revision'), value: e.revision, mono: true },
          ],
        },
        {
          title: t('endpoints.detailBehavior'),
          rows: [
            { label: t('endpoints.maxTokens'), value: String(e.maxTokens) },
            { label: t('endpoints.temperature'), value: String(e.temperature) },
            { label: t('endpoints.contextWindow'), value: String(e.contextWindow) },
            { label: t('endpoints.timeout'), value: String(e.timeoutMs) },
            { label: t('endpoints.autoApprove'), value: yes(e.autoApproveTools) },
            { label: t('endpoints.showThinking'), value: yes(e.showThinking) },
            { label: t('endpoints.reasoningEffort'), value: e.reasoningEffort || t('endpoints.effortDefault') },
            { label: t('endpoints.sync'), value: yes(!e.syncExclude) },
          ],
        },
        {
          title: t('endpoints.detailAuth'),
          rows: [
            { label: t('endpoints.apiKey'), value: e.apiKeySet ? t('common.set') : t('common.notSet') },
            { label: t('endpoints.authPlacement'), value: e.authPlacement, mono: true },
            { label: t('endpoints.headers'), value: (e.headers ?? []).map((h) => h.key).join(', '), mono: true },
          ],
        },
      ]}
    />
  );
}

function RenameModal({ endpoint, onClose, onDone }: { endpoint: EndpointDto; onClose: () => void; onDone: () => void }) {
  const { t } = useTranslation();
  const toast = useToast();
  const [name, setName] = useState(endpoint.name);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const [touched, setTouched] = useState(false);
  const missing = touched && !name.trim();
  return (
    <FormModal
      id="endpoint-rename"
      title={t('endpoints.renameTitle', { name: endpoint.name })}
      size="sm"
      busy={busy}
      error={error}
      onClose={onClose}
      onSubmit={async () => {
        setTouched(true);
        if (!name.trim()) return;
        setBusy(true);
        setError(null);
        try {
          const saved = await mux.endpoints.renameEndpoint(endpoint.id!, { name: name.trim() });
          toast.success(t('endpoints.renamed', { name: saved.name }));
          onDone();
        } catch (e) {
          setError(e);
          setBusy(false);
        }
      }}
    >
      <TextField
        id="ep-rename"
        label={t('endpoints.newName')}
        value={name}
        onChange={setName}
        error={missing ? t('errors.detail.Required') : null}
        autoFocus
      />
    </FormModal>
  );
}

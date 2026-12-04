import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, promptCatalogApi, type PromptCatalogEntryDto } from '../../api';
import { StatePill } from '../../components/Badges';
import { Banner } from '../../components/Banner';
import { Collapsible } from '../../components/Collapsible';
import { ConfirmModal } from '../../components/ConfirmModal';
import { DataTable, type Column } from '../../components/DataTable';
import { DetailModal } from '../../components/DetailModal';
import { TextAreaField } from '../../components/Fields';
import { useServerFieldErrors } from '../../components/FormField';
import { FormModal } from '../../components/FormModal';
import { JsonViewerModal } from '../../components/JsonViewerModal';
import type { MenuItem } from '../../components/ActionMenu';
import { useToast } from '../../context/ToastContext';
import { useLiveReload } from '../../hooks/useLiveReload';
import { useServerTable } from '../../hooks/useServerTable';

/** The catalog's prompt kinds (`PromptCatalog` in Mux.Core), for the kind filter. */
const KINDS = [
  'system-persona',
  'compaction',
  'task-planning',
  'title-generation',
  'tool-section',
  'tool-description',
  'tool-result',
  'file-context',
  'diagnostics',
];

type Dialog = 'view' | 'edit' | 'reset' | 'json';

/** Placeholders the default text uses that the draft no longer contains. */
export function missingPlaceholders(entry: PromptCatalogEntryDto, draft: string): string[] {
  return (entry.placeholders ?? []).filter((p) => entry.default.includes(p) && !draft.includes(p));
}

/**
 * The operational prompts (compaction, titles, tool descriptions, and the rest): their defaults, and an override per
 * prompt. Profile-scoped prompts are edited in a prompt profile and are read-only here.
 */
export function PromptCatalogTab() {
  const { t } = useTranslation();
  const toast = useToast();
  const list = useServerTable<PromptCatalogEntryDto>('promptCatalog', ['q', 'kind', 'overridden'], (q) => promptCatalogApi.list(api, q), { prefix: 'c' });
  const [dialog, setDialog] = useState<{ mode: Dialog; entry: PromptCatalogEntryDto } | null>(null);
  useLiveReload(['prompts'], () => void list.reload());
  const close = () => setDialog(null);
  const open = (mode: Dialog, entry: PromptCatalogEntryDto) => setDialog({ mode, entry });

  const status = (e: PromptCatalogEntryDto) =>
    !e.editable ? (
      <StatePill tone="neutral" label={t('prompts.profileScoped')} />
    ) : e.overridden ? (
      <StatePill tone="accent" label={t('prompts.custom')} />
    ) : (
      <span className="muted small">{t('common.default')}</span>
    );

  const columns: Column<PromptCatalogEntryDto>[] = [
    {
      id: 'name',
      header: t('prompts.colPrompt'),
      pinned: true,
      sortKey: 'key',
      mobile: 'title',
      render: (e) => (
        <span className="config-stack">
          <span className="cell-title">{e.displayName}</span>
          <span className="muted small mono">{e.key}</span>
        </span>
      ),
    },
    { id: 'kind', header: t('prompts.colKind'), sortKey: 'kind', className: 'mono', render: (e) => e.kind },
    { id: 'status', header: t('prompts.colStatus'), mobile: 'badge', render: status },
    {
      id: 'text',
      header: t('prompts.colText'),
      hideBelow: 'lg',
      render: (e) => <span className="truncate muted">{e.effective.replace(/\s+/g, ' ').slice(0, 120)}</span>,
    },
    { id: 'scope', header: t('prompts.colScope'), defaultHidden: true, render: (e) => e.scope },
  ];

  const actions = (e: PromptCatalogEntryDto): MenuItem[] => {
    const items: MenuItem[] = [{ label: t('common.view'), icon: 'eye', onSelect: () => open('view', e) }];
    if (e.editable) items.push({ label: t('prompts.editOverride'), icon: 'edit', onSelect: () => open('edit', e) });
    items.push({ label: t('common.viewJson'), icon: 'file', onSelect: () => open('json', e) });
    if (e.editable)
      items.push({
        label: t('prompts.resetDefault'),
        icon: 'refresh',
        disabled: !e.overridden,
        danger: true,
        separatorBefore: true,
        onSelect: () => open('reset', e),
      });
    return items;
  };

  return (
    <div className="record-page">
      <p className="muted small">{t('prompts.catalogHint')}</p>
      <DataTable
        tableId="promptCatalog"
        caption={t('prompts.tabCatalog')}
        columns={columns}
        rows={list.data?.items ?? []}
        rowKey={(e) => e.key}
        loading={list.loading}
        error={list.error}
        onRetry={list.reload}
        onRefresh={list.reload}
        paging={list.paging}
        onRowClick={(e) => open('view', e)}
        rowActions={actions}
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
            <select className="select select-sm" aria-label={t('prompts.filterKind')} value={list.table.filters.kind} onChange={(e) => list.table.setFilter('kind', e.target.value)}>
              <option value="">{t('prompts.filterKind')}</option>
              {KINDS.map((k) => (
                <option key={k} value={k}>
                  {k}
                </option>
              ))}
            </select>
            <select
              className="select select-sm"
              aria-label={t('prompts.filterStatus')}
              value={list.table.filters.overridden}
              onChange={(e) => list.table.setFilter('overridden', e.target.value)}
            >
              <option value="">{t('prompts.filterStatus')}</option>
              <option value="true">{t('prompts.custom')}</option>
              <option value="false">{t('common.default')}</option>
            </select>
          </>
        }
        empty={list.table.filtered ? t('table.noMatches') : t('prompts.catalogEmpty')}
      />

      {dialog?.mode === 'view' ? (
        <DetailModal
          title={dialog.entry.displayName}
          id={dialog.entry.key}
          json={dialog.entry}
          onClose={close}
          onEdit={dialog.entry.editable ? () => open('edit', dialog.entry) : undefined}
          sections={[
            {
              rows: [
                { label: t('prompts.description'), value: dialog.entry.description },
                { label: t('prompts.colKind'), value: dialog.entry.kind, mono: true },
                { label: t('prompts.colScope'), value: dialog.entry.editable ? dialog.entry.scope : t('prompts.profileScopedHint') },
                { label: t('prompts.colStatus'), value: status(dialog.entry) },
                { label: t('prompts.placeholders'), value: (dialog.entry.placeholders ?? []).join(', ') || t('common.none'), mono: true },
              ],
            },
            {
              title: t('prompts.sectionText'),
              rows: [
                { label: t('prompts.effective'), value: dialog.entry.effective, block: true },
                ...(dialog.entry.overridden ? [{ label: t('prompts.defaultText'), value: dialog.entry.default, block: true }] : []),
              ],
            },
          ]}
        />
      ) : null}
      {dialog?.mode === 'edit' ? (
        <OverrideModal
          entry={dialog.entry}
          onClose={close}
          onSaved={() => {
            close();
            void list.reload();
          }}
        />
      ) : null}
      {dialog?.mode === 'json' ? <JsonViewerModal title={dialog.entry.displayName} value={dialog.entry} onClose={close} /> : null}
      {dialog?.mode === 'reset' ? (
        <ConfirmModal
          title={t('prompts.resetTitle', { name: dialog.entry.displayName })}
          body={t('prompts.resetBody')}
          confirmLabel={t('prompts.resetDefault')}
          danger
          onClose={close}
          onConfirm={async () => {
            await promptCatalogApi.reset(api, dialog.entry.key);
            toast.success(t('prompts.resetDone', { name: dialog.entry.displayName }));
            void list.reload();
          }}
        />
      ) : null}
    </div>
  );
}

function OverrideModal({ entry, onClose, onSaved }: { entry: PromptCatalogEntryDto; onClose: () => void; onSaved: () => void }) {
  const { t } = useTranslation();
  const toast = useToast();
  const [content, setContent] = useState(entry.effective);
  const [touched, setTouched] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const server = useServerFieldErrors(error);
  const missing = missingPlaceholders(entry, content);

  const submit = async () => {
    setTouched(true);
    if (!content.trim()) return;
    setBusy(true);
    setError(null);
    try {
      await promptCatalogApi.set(api, entry.key, content);
      toast.success(t('prompts.overrideSaved', { name: entry.displayName }));
      onSaved();
    } catch (e) {
      setError(e);
      setBusy(false);
    }
  };

  return (
    <FormModal
      id="prompt-override"
      title={t('prompts.overrideTitle', { name: entry.displayName })}
      subtitle={entry.description}
      size="xl"
      busy={busy}
      error={error}
      onSubmit={submit}
      onClose={onClose}
      extraFooter={
        <button type="button" className="btn" onClick={() => setContent(entry.default)} disabled={content === entry.default}>
          {t('prompts.loadDefault')}
        </button>
      }
    >
      <TextAreaField
        id="prompt-override-text"
        label={entry.key}
        hint={entry.placeholders?.length ? t('prompts.placeholdersHint', { list: entry.placeholders.join(', ') }) : undefined}
        error={touched && !content.trim() ? t('prompts.overrideEmpty') : server('content')}
        value={content}
        onChange={setContent}
        rows={16}
        mono
      />
      {missing.length ? <Banner tone="warning">{t('prompts.placeholdersMissing', { list: missing.join(', ') })}</Banner> : null}
      <Collapsible title={t('prompts.defaultText')} copyValue={entry.default} defaultOpen={false}>
        <pre className="config-pre">{entry.default}</pre>
      </Collapsible>
    </FormModal>
  );
}

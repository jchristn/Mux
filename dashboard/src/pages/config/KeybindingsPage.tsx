import { useEffect, useState, type KeyboardEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { mux, type KeybindingCommandDto } from '../../api';
import type { MenuItem } from '../../components/ActionMenu';
import { StatePill } from '../../components/Badges';
import { Banner } from '../../components/Banner';
import { ConfirmModal } from '../../components/ConfirmModal';
import { DataTable, type Column } from '../../components/DataTable';
import { DetailModal } from '../../components/DetailModal';
import { CheckboxField, SelectField } from '../../components/Fields';
import { FormField } from '../../components/FormField';
import { FormModal } from '../../components/FormModal';
import { JsonViewerModal } from '../../components/JsonViewerModal';
import { PageHeader } from '../../components/PageHeader';
import { usePageTitle } from '../../context/PageTitleContext';
import { useToast } from '../../context/ToastContext';
import { useLiveReload } from '../../hooks/useLiveReload';
import { useServerTable } from '../../hooks/useServerTable';
import { CHORD_KEYS, buildChord, parseChord, type Chord } from './configModel';

type Dialog = 'view' | 'edit' | 'reset' | 'json';

/** Browser key names mapped to the terminal's chord vocabulary (CHORD_KEYS). */
const KEY_NAMES: Record<string, string> = {
  Enter: 'enter',
  Escape: 'escape',
  ' ': 'space',
  Tab: 'tab',
  Backspace: 'backspace',
  Delete: 'delete',
  Insert: 'insert',
  Home: 'home',
  End: 'end',
  PageUp: 'pageup',
  PageDown: 'pagedown',
  ArrowUp: 'up',
  ArrowDown: 'down',
  ArrowLeft: 'left',
  ArrowRight: 'right',
};

/** The chord a key press makes, or null for a lone modifier or a key the terminal cannot bind. */
export function chordFromKey(event: { key: string; ctrlKey: boolean; altKey: boolean; shiftKey: boolean }): Chord | null {
  const named = KEY_NAMES[event.key] ?? event.key.toLowerCase();
  if (!CHORD_KEYS.includes(named)) return null;
  return { ctrl: event.ctrlKey, alt: event.altKey, shift: event.shiftKey, key: named };
}

/** Keyboard shortcuts of the terminal app: every command with its default and current chord, and per-command overrides. */
export function KeybindingsPage() {
  const { t } = useTranslation();
  const toast = useToast();
  usePageTitle(t('keybindings.title'));
  const list = useServerTable<KeybindingCommandDto>('keybindings', ['q'], (q) => mux.keybindings.listKeybindingCommands(q));
  const [dialog, setDialog] = useState<{ mode: Dialog; command: KeybindingCommandDto } | null>(null);
  useLiveReload(['keybindings'], () => void list.reload());
  const close = () => setDialog(null);
  const open = (mode: Dialog, command: KeybindingCommandDto) => setDialog({ mode, command });
  const chord = (value: string | null | undefined) => (value ? <kbd className="config-kbd">{value}</kbd> : <span className="muted small">{t('keybindings.unbound')}</span>);

  const columns: Column<KeybindingCommandDto>[] = [
    { id: 'title', header: t('keybindings.colCommand'), pinned: true, sortKey: 'title', mobile: 'title', render: (c) => <span className="cell-title">{c.title}</span> },
    { id: 'commandId', header: t('keybindings.colId'), sortKey: 'commandId', className: 'mono', hideBelow: 'lg', render: (c) => c.commandId },
    { id: 'category', header: t('keybindings.colCategory'), sortKey: 'category', render: (c) => c.category },
    { id: 'effective', header: t('keybindings.colChord'), mobile: 'meta', render: (c) => chord(c.effectiveChord) },
    { id: 'default', header: t('keybindings.colDefault'), defaultHidden: true, render: (c) => chord(c.defaultChord) },
    { id: 'status', header: t('keybindings.colStatus'), mobile: 'badge', render: (c) => (c.overridden ? <StatePill tone="accent" label={t('keybindings.custom')} /> : null) },
  ];

  const actions = (c: KeybindingCommandDto): MenuItem[] => [
    { label: t('common.view'), icon: 'eye', onSelect: () => open('view', c) },
    { label: t('keybindings.change'), icon: 'keyboard', onSelect: () => open('edit', c) },
    { label: t('common.viewJson'), icon: 'file', onSelect: () => open('json', c) },
    { label: t('keybindings.reset'), icon: 'refresh', danger: true, separatorBefore: true, disabled: !c.overridden, onSelect: () => open('reset', c) },
  ];

  return (
    <div className="page">
      <PageHeader title={t('keybindings.title')} subtitle={t('keybindings.subtitle')} />
      <DataTable
        tableId="keybindings"
        caption={t('keybindings.title')}
        columns={columns}
        rows={list.data?.items ?? []}
        rowKey={(c) => c.commandId}
        loading={list.loading}
        error={list.error}
        onRetry={list.reload}
        onRefresh={list.reload}
        paging={list.paging}
        onRowClick={(c) => open('edit', c)}
        rowActions={actions}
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
        empty={list.table.filtered ? t('table.noMatches') : t('keybindings.empty')}
      />
      {dialog?.mode === 'view' ? (
        <DetailModal
          title={dialog.command.title}
          id={dialog.command.commandId}
          json={dialog.command}
          onClose={close}
          onEdit={() => open('edit', dialog.command)}
          sections={[
            {
              rows: [
                { label: t('keybindings.colCategory'), value: dialog.command.category },
                { label: t('keybindings.colChord'), value: chord(dialog.command.effectiveChord) },
                { label: t('keybindings.colDefault'), value: chord(dialog.command.defaultChord) },
                { label: t('keybindings.colStatus'), value: dialog.command.overridden ? t('keybindings.custom') : t('common.default') },
              ],
            },
          ]}
        />
      ) : null}
      {dialog?.mode === 'edit' ? (
        <ChordModal
          command={dialog.command}
          onClose={close}
          onSaved={() => {
            close();
            void list.reload();
          }}
        />
      ) : null}
      {dialog?.mode === 'json' ? <JsonViewerModal title={dialog.command.title} value={dialog.command} onClose={close} /> : null}
      {dialog?.mode === 'reset' ? (
        <ConfirmModal
          title={t('keybindings.resetTitle', { name: dialog.command.title })}
          body={t('keybindings.resetBody', { chord: dialog.command.defaultChord || t('keybindings.unbound') })}
          confirmLabel={t('keybindings.reset')}
          danger
          onClose={close}
          onConfirm={async () => {
            await mux.keybindings.resetKeybinding(dialog.command.commandId);
            toast.success(t('keybindings.resetDone', { name: dialog.command.title }));
            void list.reload();
          }}
        />
      ) : null}
    </div>
  );
}

function ChordModal({ command, onClose, onSaved }: { command: KeybindingCommandDto; onClose: () => void; onSaved: () => void }) {
  const { t } = useTranslation();
  const toast = useToast();
  const [value, setValue] = useState<Chord>(() => parseChord(command.effectiveChord));
  const [others, setOthers] = useState<KeybindingCommandDto[]>([]);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const text = buildChord(value);
  const conflict = text ? others.find((o) => o.commandId !== command.commandId && o.effectiveChord?.toLowerCase() === text) : undefined;

  useEffect(() => {
    mux.keybindings.listKeybindingCommands({ pageSize: 1000 }).then(
      (page) => setOthers(page.items),
      () => setOthers([]),
    );
  }, []);

  const capture = (event: KeyboardEvent<HTMLInputElement>) => {
    if (event.key === 'Tab' && !event.ctrlKey && !event.altKey && !event.shiftKey) return;
    const next = chordFromKey(event);
    event.preventDefault();
    if (next) setValue(next);
  };

  const submit = async () => {
    setBusy(true);
    setError(null);
    try {
      await mux.keybindings.setKeybinding(command.commandId, { commandId: command.commandId, chord: text });
      toast.success(text ? t('keybindings.saved', { name: command.title, chord: text }) : t('keybindings.unboundDone', { name: command.title }));
      onSaved();
    } catch (e) {
      setError(e);
      setBusy(false);
    }
  };

  return (
    <FormModal id="keybinding-form" title={t('keybindings.editTitle', { name: command.title })} subtitle={command.commandId} busy={busy} error={error} onSubmit={submit} onClose={onClose}>
      <FormField id="kb-capture" label={t('keybindings.capture')} hint={t('keybindings.captureHint')}>
        <input id="kb-capture" className="input mono config-capture" readOnly value={text || t('keybindings.unbound')} onKeyDown={capture} data-autofocus aria-describedby="kb-capture-msg" />
      </FormField>
      <div className="config-inline">
        <CheckboxField id="kb-ctrl" label={t('keybindings.ctrl')} checked={value.ctrl} onChange={(v) => setValue((c) => ({ ...c, ctrl: v }))} />
        <CheckboxField id="kb-alt" label={t('keybindings.alt')} checked={value.alt} onChange={(v) => setValue((c) => ({ ...c, alt: v }))} />
        <CheckboxField id="kb-shift" label={t('keybindings.shift')} checked={value.shift} onChange={(v) => setValue((c) => ({ ...c, shift: v }))} />
      </div>
      <SelectField
        id="kb-key"
        label={t('keybindings.key')}
        hint={t('keybindings.keyHint')}
        value={value.key}
        onChange={(v) => setValue((c) => ({ ...c, key: v }))}
        options={[['', t('keybindings.noKey')], ...CHORD_KEYS.map((k): [string, string] => [k, k])]}
      />
      <p className="muted small">{t('keybindings.defaultIs', { chord: command.defaultChord || t('keybindings.unbound') })}</p>
      {conflict ? <Banner tone="warning">{t('keybindings.conflict', { chord: text, name: conflict.title })}</Banner> : null}
    </FormModal>
  );
}

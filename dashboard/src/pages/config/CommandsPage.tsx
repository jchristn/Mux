import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { mux, type CustomCommandDto } from '../../api';
import { CopyableId } from '../../components/CopyButton';
import type { Column } from '../../components/DataTable';
import { FieldSection, NumberField, TextField } from '../../components/Fields';
import { useServerFieldErrors } from '../../components/FormField';
import { FormModal } from '../../components/FormModal';
import { useToast } from '../../context/ToastContext';
import { useLocale } from '../../i18n/runtime';
import { formatDuration } from '../../lib/format';
import { commandBody, commandToForm, copyName, joinArgs, validateCommand, type CommandForm } from './configModel';
import { RecordPage } from './RecordPage';

/** Custom slash commands (`plugins.json`): `/name` runs a command out of process and posts its output. */
export function CommandsPage() {
  const { t } = useTranslation();
  const locale = useLocale();
  const commandLine = (c: CustomCommandDto) => [c.command, joinArgs(c.args)].join(' ').trim();
  const columns: Column<CustomCommandDto>[] = [
    { id: 'name', header: t('commands.colName'), pinned: true, sortKey: 'name', mobile: 'title', render: (c) => <span className="cell-title mono">{'/' + c.name}</span> },
    { id: 'description', header: t('commands.colDescription'), mobile: 'meta', render: (c) => <span className="truncate">{c.description}</span> },
    { id: 'command', header: t('commands.colCommand'), className: 'mono', hideBelow: 'lg', render: (c) => <span className="truncate">{commandLine(c)}</span> },
    { id: 'timeout', header: t('commands.colTimeout'), className: 'num', defaultHidden: true, render: (c) => formatDuration(locale, c.timeoutMs) },
    { id: 'id', header: t('common.id'), defaultHidden: true, render: (c) => (c.id ? <CopyableId value={c.id} /> : null) },
  ];

  return (
    <RecordPage<CustomCommandDto>
      tableId="commands"
      title={t('commands.title')}
      subtitle={t('commands.subtitle')}
      liveSection="hooks"
      columns={columns}
      fetchPage={(q) => mux.plugins.listCustomCommands(q)}
      remove={(id) => mux.plugins.deleteCustomCommand(id)}
      addLabel={t('commands.add')}
      emptyIcon="zap"
      emptyTitle={t('commands.empty')}
      emptyBody={t('commands.emptyBody')}
      recordTitle={(c) => '/' + c.name}
      deleteTitle={(c) => t('commands.deleteTitle', { name: c.name })}
      deleteBody={() => t('commands.deleteBody')}
      detail={(c) => [
        {
          rows: [
            { label: t('commands.description'), value: c.description },
            { label: t('commands.command'), value: commandLine(c), mono: true, block: true },
            { label: t('commands.timeout'), value: formatDuration(locale, c.timeoutMs) },
          ],
        },
      ]}
      form={(p) => <CommandFormModal {...p} />}
    />
  );
}

function CommandFormModal({
  mode,
  source,
  rows,
  onClose,
  onSaved,
}: {
  mode: 'create' | 'edit';
  source: CustomCommandDto | null;
  rows: CustomCommandDto[];
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useTranslation();
  const toast = useToast();
  const [form, setForm] = useState<CommandForm>(() => {
    const f = commandToForm(source);
    return mode === 'edit' || !source ? f : { ...f, name: copyName(source.name, rows.map((r) => r.name)) };
  });
  const [touched, setTouched] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const server = useServerFieldErrors(error);
  const local = touched ? validateCommand(form) : {};
  const err = (field: string) => (local[field] ? t(local[field]) : server(field));
  const set = <K extends keyof CommandForm>(key: K, value: CommandForm[K]) => setForm((f) => ({ ...f, [key]: value }));

  const submit = async () => {
    setTouched(true);
    if (Object.keys(validateCommand(form)).length) return;
    setBusy(true);
    setError(null);
    try {
      const body = commandBody(form);
      const saved = mode === 'edit' && source?.id ? await mux.plugins.replaceCustomCommand(source.id, body) : await mux.plugins.createCustomCommand(body);
      toast.success(mode === 'edit' ? t('commands.saved', { name: saved.name }) : t('commands.created', { name: saved.name }));
      onSaved();
    } catch (e) {
      setError(e);
      setBusy(false);
    }
  };

  return (
    <FormModal
      id="command-form"
      title={mode === 'edit' ? t('commands.editTitle', { name: source?.name }) : source ? t('commands.duplicateTitle', { name: source.name }) : t('commands.createTitle')}
      subtitle={t('commands.formSubtitle')}
      size="lg"
      busy={busy}
      error={error}
      onSubmit={submit}
      onClose={onClose}
    >
      <FieldSection title={t('commands.sectionCommand')}>
        <TextField id="cmd-name" label={t('commands.name')} hint={t('commands.nameHint')} error={err('name')} value={form.name} onChange={(v) => set('name', v)} autoFocus mono />
        <TextField id="cmd-description" label={t('commands.description')} hint={t('commands.descriptionHint')} error={err('description')} value={form.description} onChange={(v) => set('description', v)} />
        <TextField id="cmd-command" label={t('commands.command')} hint={t('commands.commandHint')} error={err('command')} value={form.command} onChange={(v) => set('command', v)} mono />
        <TextField id="cmd-args" label={t('commands.args')} hint={t('commands.argsHint')} error={err('args')} value={form.args} onChange={(v) => set('args', v)} mono />
        <NumberField id="cmd-timeout" label={t('commands.timeout')} hint={t('commands.timeoutHint')} error={err('timeoutMs')} value={form.timeoutMs} onChange={(v) => set('timeoutMs', v)} min={1} step={1} />
      </FieldSection>
    </FormModal>
  );
}

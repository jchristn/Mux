import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, hookRecordsApi, type HookRecord } from '../../api';
import { StatePill } from '../../components/Badges';
import { CopyableId } from '../../components/CopyButton';
import type { Column } from '../../components/DataTable';
import { CheckboxField, FieldSection, NumberField, SelectField, TextField } from '../../components/Fields';
import { useServerFieldErrors } from '../../components/FormField';
import { FormModal } from '../../components/FormModal';
import { useToast } from '../../context/ToastContext';
import { useLocale } from '../../i18n/runtime';
import { formatDuration } from '../../lib/format';
import { HOOK_EVENTS, copyName, hookBody, hookToForm, isToolEvent, joinArgs, validateHook, type HookForm } from './configModel';
import { RecordPage } from './RecordPage';

/** Catalog keys of the hook events (listed so the i18n gate sees every key in use). */
const EVENT_LABEL: Record<string, string> = {
  'session-start': 'hooks.event_sessionStart',
  'user-prompt-submit': 'hooks.event_userPromptSubmit',
  'session-end': 'hooks.event_sessionEnd',
  'pre-tool-use': 'hooks.event_preToolUse',
  'post-tool-use': 'hooks.event_postToolUse',
  stop: 'hooks.event_stop',
};
const eventLabel = (event: string) => EVENT_LABEL[event];

/** Event hooks (`plugins.json`): commands that run out of process when a session event fires. */
export function HooksPage() {
  const { t } = useTranslation();
  const locale = useLocale();
  const commandLine = (h: HookRecord) => [h.command, joinArgs(h.args)].join(' ').trim();
  const event = (e: string) => (eventLabel(e) ? t(eventLabel(e)) : e);
  const columns: Column<HookRecord>[] = [
    { id: 'name', header: t('hooks.colName'), sortKey: 'name', mobile: 'title', render: (h) => (h.name ? <span className="cell-title">{h.name}</span> : <span className="muted small">{t('hooks.unnamed')}</span>) },
    { id: 'event', header: t('hooks.colEvent'), pinned: true, sortKey: 'event', mobile: 'badge', render: (h) => <StatePill tone="neutral" label={event(h.event)} title={h.event} /> },
    { id: 'matcher', header: t('hooks.colMatcher'), hideBelow: 'lg', className: 'mono', render: (h) => (isToolEvent(h.event) ? h.matcher || t('hooks.allTools') : '') },
    { id: 'command', header: t('hooks.colCommand'), className: 'mono', mobile: 'meta', render: (h) => <span className="truncate">{commandLine(h)}</span> },
    { id: 'blocking', header: t('hooks.colBlocking'), render: (h) => (h.blocking ? <StatePill tone="warning" label={t('hooks.blocking')} /> : null) },
    { id: 'timeout', header: t('hooks.colTimeout'), className: 'num', defaultHidden: true, render: (h) => formatDuration(locale, h.timeoutMs) },
    { id: 'id', header: t('common.id'), defaultHidden: true, render: (h) => (h.id ? <CopyableId value={h.id} /> : null) },
  ];

  return (
    <RecordPage<HookRecord>
      tableId="hooks"
      title={t('hooks.title')}
      subtitle={t('hooks.subtitle')}
      liveSection="hooks"
      columns={columns}
      fetchPage={(q) => hookRecordsApi.list(api, q)}
      remove={(id) => hookRecordsApi.remove(api, id)}
      addLabel={t('hooks.add')}
      emptyIcon="hook"
      emptyTitle={t('hooks.empty')}
      emptyBody={t('hooks.emptyBody')}
      recordTitle={(h) => h.name || event(h.event)}
      deleteTitle={(h) => t('hooks.deleteTitle', { name: h.name || event(h.event) })}
      deleteBody={() => t('hooks.deleteBody')}
      detail={(h) => [
        {
          rows: [
            { label: t('hooks.event'), value: event(h.event) },
            ...(isToolEvent(h.event) ? [{ label: t('hooks.matcher'), value: h.matcher || t('hooks.allTools'), mono: true }] : []),
            { label: t('hooks.command'), value: commandLine(h), mono: true, block: true },
            { label: t('hooks.blocking'), value: h.blocking ? t('common.yes') : t('common.no') },
            { label: t('hooks.timeout'), value: formatDuration(locale, h.timeoutMs) },
          ],
        },
      ]}
      form={(p) => <HookFormModal {...p} />}
    />
  );
}

function HookFormModal({
  mode,
  source,
  rows,
  onClose,
  onSaved,
}: {
  mode: 'create' | 'edit';
  source: HookRecord | null;
  rows: HookRecord[];
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useTranslation();
  const toast = useToast();
  const [form, setForm] = useState<HookForm>(() => {
    const f = hookToForm(source);
    return mode === 'create' && source?.name ? { ...f, name: copyName(source.name, rows.map((r) => r.name)) } : f;
  });
  const [touched, setTouched] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const server = useServerFieldErrors(error);
  const local = touched ? validateHook(form) : {};
  const err = (field: string) => (local[field] ? t(local[field]) : server(field));
  const set = <K extends keyof HookForm>(key: K, value: HookForm[K]) => setForm((f) => ({ ...f, [key]: value }));

  const submit = async () => {
    setTouched(true);
    if (Object.keys(validateHook(form)).length) return;
    setBusy(true);
    setError(null);
    try {
      const body = hookBody(form);
      if (mode === 'edit' && source?.id) await hookRecordsApi.replace(api, source.id, body);
      else await hookRecordsApi.create(api, body);
      toast.success(mode === 'edit' ? t('hooks.saved') : t('hooks.created'));
      onSaved();
    } catch (e) {
      setError(e);
      setBusy(false);
    }
  };

  return (
    <FormModal
      id="hook-form"
      title={mode === 'edit' ? t('hooks.editTitle') : source ? t('hooks.duplicateTitle') : t('hooks.createTitle')}
      subtitle={t('hooks.formSubtitle')}
      size="lg"
      busy={busy}
      error={error}
      onSubmit={submit}
      onClose={onClose}
    >
      <FieldSection title={t('hooks.sectionWhen')}>
        <SelectField
          id="hook-event"
          label={t('hooks.event')}
          hint={t('hooks.eventHint')}
          error={err('event')}
          value={form.event}
          onChange={(v) => set('event', v)}
          options={HOOK_EVENTS.map((e): [string, string] => [e, t(eventLabel(e))])}
        />
        <TextField id="hook-name" label={t('hooks.name')} hint={t('hooks.nameHint')} error={err('name')} value={form.name} onChange={(v) => set('name', v)} autoFocus />
        {isToolEvent(form.event) ? (
          <TextField id="hook-matcher" label={t('hooks.matcher')} hint={t('hooks.matcherHint')} error={err('matcher')} value={form.matcher} onChange={(v) => set('matcher', v)} mono />
        ) : null}
      </FieldSection>
      <FieldSection title={t('hooks.sectionRun')}>
        <TextField id="hook-command" label={t('hooks.command')} hint={t('hooks.commandHint')} error={err('command')} value={form.command} onChange={(v) => set('command', v)} mono />
        <TextField id="hook-args" label={t('hooks.args')} hint={t('hooks.argsHint')} error={err('args')} value={form.args} onChange={(v) => set('args', v)} mono />
        <NumberField id="hook-timeout" label={t('hooks.timeout')} hint={t('hooks.timeoutHint')} error={err('timeoutMs')} value={form.timeoutMs} onChange={(v) => set('timeoutMs', v)} min={1} step={1} />
        <CheckboxField id="hook-blocking" label={t('hooks.blocking')} hint={t('hooks.blockingHint')} checked={form.blocking} onChange={(v) => set('blocking', v)} />
      </FieldSection>
    </FormModal>
  );
}

import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, endpointsApi, subagentsApi, type SubagentDto } from '../../api';
import { StatePill } from '../../components/Badges';
import { CopyableId } from '../../components/CopyButton';
import type { Column } from '../../components/DataTable';
import { FieldSection, NumberField, SelectField, TextAreaField, TextField } from '../../components/Fields';
import { useServerFieldErrors } from '../../components/FormField';
import { FormModal } from '../../components/FormModal';
import { useToast } from '../../context/ToastContext';
import { ISOLATIONS, TOOL_NAMES, copyName, subagentBody, subagentToForm, validateSubagent, type SubagentForm } from './configModel';
import { RecordPage } from './RecordPage';

/** Catalog keys of the isolation choices ('' inherits the per-call default, none). */
const ISOLATION_LABEL: Record<string, string> = {
  '': 'subagents.isolationDefault',
  none: 'subagents.isolationNone',
  worktree: 'subagents.isolationWorktree',
};

/** Subagents: named, isolated agents the model can delegate a task to with spawn_subagent. */
export function SubagentsPage() {
  const { t } = useTranslation();
  const tools = (s: SubagentDto) => (s.allowedTools?.length ? s.allowedTools.join(', ') : t('subagents.allTools'));
  const columns: Column<SubagentDto>[] = [
    { id: 'name', header: t('subagents.colName'), pinned: true, sortKey: 'name', mobile: 'title', render: (s) => <span className="cell-title">{s.name}</span> },
    { id: 'description', header: t('subagents.colDescription'), mobile: 'meta', render: (s) => <span className="truncate">{s.description}</span> },
    { id: 'endpoint', header: t('subagents.colEndpoint'), hideBelow: 'lg', render: (s) => (s.endpointName ? <span className="mono">{s.endpointName}</span> : <span className="muted small">{t('subagents.inheritEndpoint')}</span>) },
    { id: 'tools', header: t('subagents.colTools'), defaultHidden: true, render: (s) => <span className="truncate mono">{tools(s)}</span> },
    {
      id: 'isolation',
      header: t('subagents.colIsolation'),
      mobile: 'badge',
      render: (s) => (s.isolation === 'worktree' ? <StatePill tone="info" label={t(ISOLATION_LABEL.worktree)} /> : null),
    },
    { id: 'id', header: t('common.id'), defaultHidden: true, render: (s) => (s.id ? <CopyableId value={s.id} /> : null) },
  ];

  return (
    <RecordPage<SubagentDto>
      tableId="subagents"
      title={t('subagents.title')}
      subtitle={t('subagents.subtitle')}
      liveSection="subagents"
      columns={columns}
      fetchPage={(q) => subagentsApi.list(api, q)}
      remove={(id) => subagentsApi.remove(api, id)}
      addLabel={t('subagents.add')}
      emptyIcon="bot"
      emptyTitle={t('subagents.empty')}
      emptyBody={t('subagents.emptyBody')}
      deleteTitle={(s) => t('subagents.deleteTitle', { name: s.name })}
      deleteBody={() => t('subagents.deleteBody')}
      detail={(s) => [
        {
          rows: [
            { label: t('subagents.description'), value: s.description },
            { label: t('subagents.endpoint'), value: s.endpointName || t('subagents.inheritEndpoint'), mono: !!s.endpointName },
            { label: t('subagents.allowedTools'), value: tools(s), mono: true },
            { label: t('subagents.maxIterations'), value: s.maxIterations ?? t('subagents.inheritIterations') },
            { label: t('subagents.isolation'), value: t(ISOLATION_LABEL[s.isolation ?? ''] ?? ISOLATION_LABEL['']) },
          ],
        },
        { title: t('subagents.systemPrompt'), rows: [{ label: t('subagents.systemPrompt'), value: s.systemPrompt, block: true }] },
      ]}
      form={(p) => <SubagentFormModal {...p} />}
    />
  );
}

function SubagentFormModal({
  mode,
  source,
  rows,
  onClose,
  onSaved,
}: {
  mode: 'create' | 'edit';
  source: SubagentDto | null;
  rows: SubagentDto[];
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useTranslation();
  const toast = useToast();
  const [form, setForm] = useState<SubagentForm>(() => {
    const f = subagentToForm(source);
    return mode === 'edit' || !source ? f : { ...f, name: copyName(source.name, rows.map((r) => r.name)) };
  });
  const [endpoints, setEndpoints] = useState<string[]>([]);
  const [touched, setTouched] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const server = useServerFieldErrors(error);
  const local = touched ? validateSubagent(form) : {};
  const err = (field: string) => (local[field] ? t(local[field]) : server(field));
  const set = <K extends keyof SubagentForm>(key: K, value: SubagentForm[K]) => setForm((f) => ({ ...f, [key]: value }));

  useEffect(() => {
    endpointsApi.list(api, { pageSize: 1000, sortBy: 'name' }).then(
      (page) => setEndpoints(page.items.map((e) => e.name)),
      () => setEndpoints([]),
    );
  }, []);

  const endpointOptions: Array<[string, string]> = [
    ['', t('subagents.inheritEndpoint')],
    ...[...new Set([...endpoints, ...(form.endpointName ? [form.endpointName] : [])])].map((n): [string, string] => [n, n]),
  ];
  const toolChoices = [...new Set([...TOOL_NAMES, ...form.allowedTools])];
  const toggleTool = (tool: string, on: boolean) =>
    set('allowedTools', on ? [...form.allowedTools, tool] : form.allowedTools.filter((x) => x !== tool));

  const submit = async () => {
    setTouched(true);
    if (Object.keys(validateSubagent(form)).length) return;
    setBusy(true);
    setError(null);
    try {
      const body = subagentBody(form);
      const saved = mode === 'edit' && source?.id ? await subagentsApi.replace(api, source.id, body) : await subagentsApi.create(api, body);
      toast.success(mode === 'edit' ? t('subagents.saved', { name: saved.name }) : t('subagents.created', { name: saved.name }));
      onSaved();
    } catch (e) {
      setError(e);
      setBusy(false);
    }
  };

  return (
    <FormModal
      id="subagent-form"
      title={mode === 'edit' ? t('subagents.editTitle', { name: source?.name }) : source ? t('subagents.duplicateTitle', { name: source.name }) : t('subagents.createTitle')}
      subtitle={t('subagents.formSubtitle')}
      size="xl"
      busy={busy}
      error={error}
      onSubmit={submit}
      onClose={onClose}
    >
      <FieldSection title={t('subagents.sectionIdentity')}>
        <TextField id="sag-name" label={t('subagents.name')} hint={mode === 'edit' ? t('subagents.nameFixed') : t('subagents.nameHint')} error={err('name')} value={form.name} onChange={(v) => set('name', v)} disabled={mode === 'edit'} autoFocus={mode !== 'edit'} mono />
        <TextField id="sag-description" label={t('subagents.description')} hint={t('subagents.descriptionHint')} error={err('description')} value={form.description} onChange={(v) => set('description', v)} />
      </FieldSection>
      <TextAreaField id="sag-prompt" label={t('subagents.systemPrompt')} hint={t('subagents.systemPromptHint')} error={err('systemPrompt')} value={form.systemPrompt} onChange={(v) => set('systemPrompt', v)} rows={10} mono />
      <FieldSection title={t('subagents.sectionLimits')}>
        <SelectField id="sag-endpoint" label={t('subagents.endpoint')} hint={t('subagents.endpointHint')} error={err('endpointName')} value={form.endpointName} onChange={(v) => set('endpointName', v)} options={endpointOptions} />
        <NumberField id="sag-iterations" label={t('subagents.maxIterations')} hint={t('subagents.maxIterationsHint')} error={err('maxIterations')} value={form.maxIterations} onChange={(v) => set('maxIterations', v)} min={1} step={1} />
        <SelectField
          id="sag-isolation"
          label={t('subagents.isolation')}
          hint={t('subagents.isolationHint')}
          error={err('isolation')}
          value={form.isolation}
          onChange={(v) => set('isolation', v)}
          options={ISOLATIONS.map((v): [string, string] => [v, t(ISOLATION_LABEL[v])])}
        />
      </FieldSection>
      <fieldset className="plain-fieldset field">
        <legend className="field-label">{t('subagents.allowedTools')}</legend>
        <span className="field-hint">{t('subagents.allowedToolsHint')}</span>
        <ul className="check-list config-tool-checks">
          {toolChoices.map((tool) => (
            <li key={tool}>
              <label className="checkbox">
                <input type="checkbox" checked={form.allowedTools.includes(tool)} onChange={(e) => toggleTool(tool, e.target.checked)} />
                <span className="mono">{tool}</span>
              </label>
            </li>
          ))}
        </ul>
        {err('allowedTools') ? (
          <span className="field-error" role="alert">
            {err('allowedTools')}
          </span>
        ) : null}
      </fieldset>
    </FormModal>
  );
}

import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useSearchParams } from 'react-router';
import { mux, type PromptProfileDto } from '../../api';
import { StatePill } from '../../components/Badges';
import { CopyableId } from '../../components/CopyButton';
import type { Column } from '../../components/DataTable';
import { CheckboxField, TextAreaField, TextField } from '../../components/Fields';
import { useServerFieldErrors } from '../../components/FormField';
import { FormModal } from '../../components/FormModal';
import { PageHeader } from '../../components/PageHeader';
import { usePageTitle } from '../../context/PageTitleContext';
import { useToast } from '../../context/ToastContext';
import { copyName, promptBody, promptToForm, type PromptForm } from './configModel';
import { PromptCatalogTab } from './PromptCatalogTab';
import { RecordPage } from './RecordPage';

type Tab = 'profiles' | 'catalog';

/** Prompt profiles (the persona prompts, one active at a time) and the operational prompt catalog. */
export function PromptsPage() {
  const { t } = useTranslation();
  usePageTitle(t('prompts.title'));
  const [params, setParams] = useSearchParams();
  const tab: Tab = params.get('tab') === 'catalog' ? 'catalog' : 'profiles';
  const select = (next: Tab) => setParams(next === 'profiles' ? {} : { tab: next }, { replace: true });
  return (
    <div className="page">
      <PageHeader title={t('prompts.title')} subtitle={t('prompts.subtitle')} />
      <div className="tabs" role="tablist" aria-label={t('prompts.title')}>
        <button type="button" role="tab" id="prompts-tab-profiles" aria-controls="prompts-panel" aria-selected={tab === 'profiles'} onClick={() => select('profiles')}>
          {t('prompts.tabProfiles')}
        </button>
        <button type="button" role="tab" id="prompts-tab-catalog" aria-controls="prompts-panel" aria-selected={tab === 'catalog'} onClick={() => select('catalog')}>
          {t('prompts.tabCatalog')}
        </button>
      </div>
      <div role="tabpanel" id="prompts-panel" aria-labelledby={'prompts-tab-' + tab} className="config-tab-panel">
        {tab === 'profiles' ? <ProfilesTab /> : <PromptCatalogTab />}
      </div>
    </div>
  );
}

function ProfilesTab() {
  const { t } = useTranslation();
  const toast = useToast();
  const preview = (text: string | null | undefined) => (text?.trim() ? text.replace(/\s+/g, ' ').slice(0, 120) : t('prompts.inherits'));
  const columns: Column<PromptProfileDto>[] = [
    {
      id: 'name',
      header: t('prompts.colName'),
      pinned: true,
      sortKey: 'name',
      mobile: 'title',
      render: (p) => (
        <span className="cell-title">
          {p.name}
          {p.isActive ? <StatePill tone="accent" label={t('prompts.active')} /> : null}
        </span>
      ),
    },
    { id: 'system', header: t('prompts.colSystem'), render: (p) => <span className={'truncate' + (p.systemPrompt?.trim() ? '' : ' muted')}>{preview(p.systemPrompt)}</span> },
    { id: 'id', header: t('common.id'), defaultHidden: true, render: (p) => (p.id ? <CopyableId value={p.id} /> : null) },
  ];
  const block = (text: string | null | undefined) => (text?.trim() ? text : t('prompts.inherits'));
  return (
    <RecordPage<PromptProfileDto>
      embedded
      prefix="p"
      tableId="prompts"
      title={t('prompts.title')}
      subtitle={t('prompts.subtitle')}
      liveSection="prompts"
      columns={columns}
      fetchPage={(q) => mux.prompts.listPromptProfiles(q)}
      remove={(id) => mux.prompts.deletePromptProfile(id)}
      addLabel={t('prompts.add')}
      emptyIcon="fileText"
      emptyTitle={t('prompts.empty')}
      emptyBody={t('prompts.emptyBody')}
      deleteTitle={(p) => t('prompts.deleteTitle', { name: p.name })}
      deleteBody={(p) => (p.isActive ? t('prompts.deleteActiveBody') : t('prompts.deleteBody'))}
      extraActions={(p, list) => [
        {
          label: t('prompts.activate'),
          icon: 'check',
          disabled: p.isActive,
          onSelect: async () => {
            try {
              await mux.prompts.activatePromptProfile(p.id!);
              toast.success(t('prompts.activated', { name: p.name }));
              void list.reload();
            } catch (e) {
              toast.error(e);
            }
          },
        },
      ]}
      detail={(p) => [
        { rows: [{ label: t('prompts.isActive'), value: p.isActive ? t('common.yes') : t('common.no') }] },
        {
          title: t('prompts.sectionPrompts'),
          rows: [
            { label: t('prompts.systemPrompt'), value: block(p.systemPrompt), block: true },
            { label: t('prompts.toolsDisabledPrompt'), value: block(p.toolsDisabledPrompt), block: true },
            { label: t('prompts.compactionPrompt'), value: block(p.compactionPrompt), block: true },
          ],
        },
      ]}
      form={(props) => <PromptFormModal {...props} />}
    />
  );
}

function PromptFormModal({
  mode,
  source,
  rows,
  onClose,
  onSaved,
}: {
  mode: 'create' | 'edit';
  source: PromptProfileDto | null;
  rows: PromptProfileDto[];
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useTranslation();
  const toast = useToast();
  const [form, setForm] = useState<PromptForm>(() => {
    const f = promptToForm(source);
    return mode === 'edit' || !source ? f : { ...f, name: copyName(source.name, rows.map((r) => r.name)), isActive: false };
  });
  const [touched, setTouched] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const server = useServerFieldErrors(error);
  const nameMissing = touched && !form.name.trim();
  const set = <K extends keyof PromptForm>(key: K, value: PromptForm[K]) => setForm((f) => ({ ...f, [key]: value }));

  const submit = async () => {
    setTouched(true);
    if (!form.name.trim()) return;
    setBusy(true);
    setError(null);
    try {
      const body = promptBody(form);
      const saved = mode === 'edit' && source?.id ? await mux.prompts.replacePromptProfile(source.id, body) : await mux.prompts.createPromptProfile(body);
      toast.success(mode === 'edit' ? t('prompts.saved', { name: saved.name }) : t('prompts.created', { name: saved.name }));
      onSaved();
    } catch (e) {
      setError(e);
      setBusy(false);
    }
  };

  return (
    <FormModal
      id="prompt-form"
      title={mode === 'edit' ? t('prompts.editTitle', { name: source?.name }) : source ? t('prompts.duplicateTitle', { name: source.name }) : t('prompts.createTitle')}
      subtitle={t('prompts.formSubtitle')}
      size="xl"
      busy={busy}
      error={error}
      onSubmit={submit}
      onClose={onClose}
    >
      <div className="form-grid form-grid-2">
        <TextField
          id="prompt-name"
          label={t('prompts.name')}
          hint={mode === 'edit' ? t('prompts.nameFixed') : undefined}
          error={nameMissing ? t('errors.detail.Required') : server('name')}
          value={form.name}
          onChange={(v) => set('name', v)}
          disabled={mode === 'edit'}
          autoFocus={mode !== 'edit'}
        />
        <CheckboxField id="prompt-active" label={t('prompts.isActive')} hint={t('prompts.isActiveHint')} checked={form.isActive} onChange={(v) => set('isActive', v)} />
      </div>
      <TextAreaField id="prompt-system" label={t('prompts.systemPrompt')} hint={t('prompts.systemPromptHint')} error={server('systemPrompt')} value={form.systemPrompt} onChange={(v) => set('systemPrompt', v)} rows={12} mono />
      <TextAreaField id="prompt-tools-disabled" label={t('prompts.toolsDisabledPrompt')} hint={t('prompts.toolsDisabledHint')} value={form.toolsDisabledPrompt} onChange={(v) => set('toolsDisabledPrompt', v)} rows={6} mono />
      <TextAreaField id="prompt-compaction" label={t('prompts.compactionPrompt')} hint={t('prompts.compactionHint')} value={form.compactionPrompt} onChange={(v) => set('compactionPrompt', v)} rows={5} mono />
    </FormModal>
  );
}

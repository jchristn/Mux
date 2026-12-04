import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { mux, ifMatch, type EndpointDto, type RequestBody } from '../../api';
import {
  CheckboxField,
  FieldSection,
  NumberField,
  SecretField,
  SelectField,
  TextField,
} from '../../components/Fields';
import { useServerFieldErrors } from '../../components/FormField';
import { FormModal } from '../../components/FormModal';
import { Icon } from '../../components/Icon';
import { useToast } from '../../context/ToastContext';
import { errorText } from '../../lib/errors';
import {
  ADAPTERS,
  AUTH_PLACEMENTS,
  REASONING_EFFORTS,
  blankEndpoint,
  isOpenAiFamily,
  toForm,
  toPatch,
  usesApiKey,
  usesApiVersion,
  usesParameterName,
  usesProject,
  usesRegion,
  validate,
  type EndpointForm,
} from './endpointModel';

/**
 * Create, edit, or duplicate an endpoint. Edits send only the changed fields with the endpoint's revision
 * (`If-Match`), so a concurrent change from the terminal or another machine answers 412 instead of being overwritten.
 */
export function EndpointFormModal({
  source,
  mode,
  onClose,
  onSaved,
  makeDefault = false,
}: {
  source: EndpointDto | null;
  mode: 'create' | 'edit';
  onClose: () => void;
  onSaved: (endpoint: EndpointDto) => void;
  makeDefault?: boolean;
}) {
  const { t } = useTranslation();
  const toast = useToast();
  const original = useMemo(() => (source && mode === 'edit' ? toForm(source) : null), [source, mode]);
  const [form, setForm] = useState<EndpointForm>(() => {
    if (!source) return blankEndpoint(makeDefault);
    const copy = toForm(source);
    return mode === 'edit' ? copy : { ...copy, name: t('endpoints.duplicateName', { name: source.name }), isDefault: false };
  });
  const [touched, setTouched] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const [models, setModels] = useState<string[] | null>(null);
  const [modelsBusy, setModelsBusy] = useState(false);
  const [modelsError, setModelsError] = useState<string | null>(null);
  const server = useServerFieldErrors(error);
  const local = touched ? validate(form) : {};
  const err = (field: string) => (local[field] ? t(local[field]) : server(field));
  const set = <K extends keyof EndpointForm>(key: K, value: EndpointForm[K]) => setForm((f) => ({ ...f, [key]: value }));

  const title =
    mode === 'edit'
      ? t('endpoints.editTitle', { name: source?.name })
      : source
        ? t('endpoints.duplicateTitle', { name: source.name })
        : t('endpoints.createTitle');

  const submit = async () => {
    setTouched(true);
    if (Object.keys(validate(form)).length) return;
    setBusy(true);
    setError(null);
    try {
      let saved: EndpointDto;
      if (mode === 'edit' && source?.id) {
        const patch = toPatch(form, original);
        saved = Object.keys(patch).length ? await mux.endpoints.patchEndpoint(source.id, patch, ifMatch(source.revision)) : source;
        toast.success(t('endpoints.saved', { name: saved.name }));
      } else {
        // A duplicate keeps the source's stored secrets through the server route, then applies the form's changes.
        if (source?.id && !form.apiKey && source.apiKeySet) {
          const copy = await mux.endpoints.duplicateEndpoint(source.id, { name: form.name.trim() });
          const patch = toPatch({ ...form }, { ...toForm(copy), name: form.name.trim() });
          saved = Object.keys(patch).length && copy.id ? await mux.endpoints.patchEndpoint(copy.id, patch, ifMatch(copy.revision)) : copy;
        } else {
          saved = await mux.endpoints.createEndpoint(toPatch(form, null) as RequestBody<EndpointDto>);
        }
        toast.success(t('endpoints.created', { name: saved.name }));
      }
      onSaved(saved);
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  };

  const fetchModels = async () => {
    if (!source?.id) return;
    setModelsBusy(true);
    setModelsError(null);
    try {
      const result = await mux.endpoints.listEndpointModels(source.id);
      if (result.success) setModels(result.models);
      else setModelsError(result.errorMessage || result.errorCode || '');
    } catch (e) {
      setModelsError(t(errorText(e).key, errorText(e).values));
    } finally {
      setModelsBusy(false);
    }
  };

  const adapter = form.adapterType;
  return (
    <FormModal
      id="endpoint-form"
      title={title}
      subtitle={t('endpoints.subtitle')}
      size="lg"
      busy={busy}
      error={error}
      onSubmit={submit}
      onClose={onClose}
    >
      <FieldSection title={t('endpoints.sectionConnection')}>
        <TextField
          id="ep-name"
          label={t('endpoints.name')}
          hint={mode === 'edit' ? t('endpoints.nameFixed') : t('endpoints.nameHint')}
          error={err('name')}
          value={form.name}
          onChange={(v) => set('name', v)}
          disabled={mode === 'edit'}
          autoFocus={mode !== 'edit'}
        />
        <SelectField
          id="ep-adapter"
          label={t('endpoints.adapter')}
          hint={t('endpoints.adapterHint')}
          value={adapter}
          onChange={(v) => set('adapterType', v)}
          options={ADAPTERS.map((a) => [a, a])}
        />
        {adapter === 'ollama-cloud' ? null : (
          <TextField
            id="ep-base-url"
            label={t('endpoints.baseUrl')}
            hint={t('endpoints.baseUrlHint')}
            error={err('baseUrl')}
            value={form.baseUrl}
            onChange={(v) => set('baseUrl', v)}
            mono
          />
        )}
        {usesRegion(adapter) ? (
          <TextField id="ep-region" label={t('endpoints.region')} hint={t('endpoints.regionHint')} value={form.region} onChange={(v) => set('region', v)} mono />
        ) : null}
        {usesProject(adapter) ? (
          <TextField id="ep-project" label={t('endpoints.project')} hint={t('endpoints.projectHint')} value={form.project} onChange={(v) => set('project', v)} mono />
        ) : null}
        {usesApiVersion(adapter) ? (
          <TextField id="ep-api-version" label={t('endpoints.apiVersion')} hint={t('endpoints.apiVersionHint')} value={form.apiVersion} onChange={(v) => set('apiVersion', v)} mono />
        ) : null}
      </FieldSection>

      <FieldSection title={t('endpoints.sectionModel')}>
        <div className="field-with-action">
          <TextField
            id="ep-model"
            label={t('endpoints.model')}
            hint={
              models
                ? t('endpoints.modelsFound', { count: models.length })
                : modelsError !== null
                  ? t('endpoints.modelsFailed', { error: modelsError })
                  : source?.id
                    ? t('endpoints.modelHint')
                    : t('endpoints.modelsSaveFirst')
            }
            error={err('model')}
            value={form.model}
            onChange={(v) => set('model', v)}
            mono
          />
          {source?.id ? (
            <button type="button" className="btn btn-sm" onClick={fetchModels} disabled={modelsBusy}>
              <Icon name="list" size={14} />
              {modelsBusy ? t('endpoints.fetchingModels') : t('endpoints.fetchModels')}
            </button>
          ) : null}
        </div>
        {models && models.length ? (
          <SelectField
            id="ep-model-pick"
            label={t('endpoints.listModels')}
            value={models.includes(form.model) ? form.model : ''}
            onChange={(v) => v && set('model', v)}
            options={[['', '...'] as [string, string], ...models.map((m) => [m, m] as [string, string])]}
          />
        ) : null}
        <NumberField id="ep-max-tokens" label={t('endpoints.maxTokens')} hint={t('endpoints.maxTokensHint')} error={err('maxTokens')} value={form.maxTokens} onChange={(v) => set('maxTokens', v)} min={1} />
        <NumberField id="ep-temperature" label={t('endpoints.temperature')} hint={t('endpoints.temperatureHint')} error={err('temperature')} value={form.temperature} onChange={(v) => set('temperature', v)} min={0} max={2} step={0.1} />
        <NumberField id="ep-context" label={t('endpoints.contextWindow')} hint={t('endpoints.contextWindowHint')} error={err('contextWindow')} value={form.contextWindow} onChange={(v) => set('contextWindow', v)} min={1} />
        <SelectField
          id="ep-effort"
          label={t('endpoints.reasoningEffort')}
          hint={t('endpoints.reasoningEffortHint')}
          value={form.reasoningEffort}
          onChange={(v) => set('reasoningEffort', v)}
          options={REASONING_EFFORTS.map((e) => [e, e || t('endpoints.effortDefault')])}
        />
      </FieldSection>

      <FieldSection title={t('endpoints.sectionBehavior')}>
        <CheckboxField id="ep-default" label={t('endpoints.isDefault')} hint={t('endpoints.isDefaultHint')} checked={form.isDefault} onChange={(v) => set('isDefault', v)} />
        <CheckboxField id="ep-thinking" label={t('endpoints.showThinking')} hint={t('endpoints.showThinkingHint')} checked={form.showThinking} onChange={(v) => set('showThinking', v)} />
        <CheckboxField id="ep-auto" label={t('endpoints.autoApprove')} hint={t('endpoints.autoApproveHint')} checked={form.autoApproveTools} onChange={(v) => set('autoApproveTools', v)} />
        <NumberField id="ep-auto-seconds" label={t('endpoints.autoApproveSeconds')} hint={t('endpoints.autoApproveSecondsHint')} value={form.toolAutoApproveSeconds} onChange={(v) => set('toolAutoApproveSeconds', v)} min={0} placeholder={t('endpoints.inheritGlobal')} />
        <NumberField id="ep-iterations" label={t('endpoints.maxIterations')} hint={t('endpoints.maxIterationsHint')} value={form.maxAgentIterations} onChange={(v) => set('maxAgentIterations', v)} min={1} placeholder={t('endpoints.inheritGlobal')} />
        <NumberField id="ep-timeout" label={t('endpoints.timeout')} hint={t('endpoints.timeoutHint')} value={form.timeoutMs} onChange={(v) => set('timeoutMs', v)} min={1000} />
      </FieldSection>

      {usesApiKey(adapter) ? (
        <FieldSection title={t('endpoints.sectionAuth')}>
          {isOpenAiFamily(adapter) ? (
            <SelectField
              id="ep-placement"
              label={t('endpoints.authPlacement')}
              hint={t('endpoints.authPlacementHint')}
              value={form.authPlacement}
              onChange={(v) => set('authPlacement', v)}
              options={AUTH_PLACEMENTS.map((p) => [
                p,
                t(p === 'bearer' ? 'endpoints.placementBearer' : p === 'header' ? 'endpoints.placementHeader' : 'endpoints.placementQuery'),
              ])}
            />
          ) : null}
          <SecretField
            id="ep-key"
            label={t('endpoints.apiKey')}
            hint={t('endpoints.apiKeyHint')}
            value={form.apiKey}
            onChange={(v) => set('apiKey', v)}
            isSet={form.apiKeySet}
            setText={t('endpoints.apiKeySetPlaceholder')}
            notSetText={t('endpoints.apiKeyNotSetPlaceholder')}
          />
          {usesParameterName(adapter, form.authPlacement) ? (
            <TextField id="ep-param" label={t('endpoints.authParameterName')} hint={t('endpoints.authParameterNameHint')} error={err('authParameterName')} value={form.authParameterName} onChange={(v) => set('authParameterName', v)} mono />
          ) : null}
        </FieldSection>
      ) : null}

      <HeadersEditor form={form} setForm={setForm} />

      <FieldSection title={t('endpoints.sectionSync')}>
        <CheckboxField id="ep-sync" label={t('endpoints.sync')} hint={t('endpoints.syncHint')} checked={form.sync} onChange={(v) => set('sync', v)} />
      </FieldSection>
    </FormModal>
  );
}

function HeadersEditor({ form, setForm }: { form: EndpointForm; setForm: (update: (f: EndpointForm) => EndpointForm) => void }) {
  const { t } = useTranslation();
  const update = (index: number, key: 'key' | 'value', value: string) =>
    setForm((f) => ({ ...f, headers: f.headers.map((h, i) => (i === index ? { ...h, [key]: value } : h)) }));
  return (
    <fieldset className="plain-fieldset form-section">
      <legend className="section-title">{t('endpoints.sectionHeaders')}</legend>
      <p className="field-hint">{t('endpoints.headersHint')}</p>
      <div className="form-stack">
        {form.headers.map((header, index) => (
          <div className="header-row" key={index}>
            <input
              className="input mono"
              aria-label={t('endpoints.headerName')}
              placeholder={t('endpoints.headerName')}
              value={header.key}
              onChange={(e) => update(index, 'key', e.target.value)}
            />
            <input
              className="input mono"
              aria-label={t('endpoints.headerValue')}
              placeholder={header.valueSet ? t('endpoints.headerValueSet') : t('endpoints.headerValue')}
              value={header.value}
              onChange={(e) => update(index, 'value', e.target.value)}
            />
            <button
              type="button"
              className="icon-btn"
              aria-label={t('endpoints.removeHeader', { name: header.key })}
              title={t('endpoints.removeHeader', { name: header.key })}
              onClick={() => setForm((f) => ({ ...f, headers: f.headers.filter((_, i) => i !== index) }))}
            >
              <Icon name="trash" size={16} />
            </button>
          </div>
        ))}
        <div>
          <button
            type="button"
            className="btn btn-sm"
            onClick={() => setForm((f) => ({ ...f, headers: [...f.headers, { key: '', value: '', valueSet: false }] }))}
          >
            <Icon name="plus" size={14} />
            {t('endpoints.addHeader')}
          </button>
        </div>
      </div>
    </fieldset>
  );
}

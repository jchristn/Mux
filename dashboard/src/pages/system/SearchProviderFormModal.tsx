import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { mux, ifMatch, type SearchProviderDto } from '../../api';
import { CheckboxField, NumberField, SecretField, SelectField, TextField } from '../../components/Fields';
import { useServerFieldErrors } from '../../components/FormField';
import { FormModal } from '../../components/FormModal';
import { useToast } from '../../context/ToastContext';
import { providerInput, validateProvider, type ProviderForm } from './searchModel';

/** Create, edit, or duplicate a web search provider. A blank key keeps the stored one (or the source's, for a copy). */
export function SearchProviderFormModal({
  source,
  mode,
  providerTypes,
  onClose,
  onSaved,
}: {
  source: SearchProviderDto | null;
  mode: 'create' | 'edit';
  providerTypes: string[];
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useTranslation();
  const toast = useToast();
  const editing = mode === 'edit' && !!source;
  const [form, setForm] = useState<ProviderForm>(() => ({
    name: source ? (editing ? source.name : t('search.copyName', { name: source.name })) : '',
    providerType: source?.providerType ?? providerTypes[0] ?? '',
    endpoint: source?.endpoint ?? '',
    apiKey: '',
    enabled: source?.enabled ?? true,
    isDefault: editing ? source!.isDefault : false,
    timeoutMs: source?.timeoutMs ?? 15000,
  }));
  const [touched, setTouched] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const serverField = useServerFieldErrors(error);
  const problems = touched ? validateProvider(form) : {};
  const set = <K extends keyof ProviderForm>(key: K, value: ProviderForm[K]) =>
    setForm((f) => ({ ...f, [key]: value }));
  const fieldError = (key: keyof ProviderForm) => (problems[key] ? t(problems[key]!) : serverField(key));

  return (
    <FormModal
      id="search-provider"
      title={editing ? t('search.editTitle', { name: source!.name }) : t('search.createTitle')}
      busy={busy}
      error={error}
      onClose={onClose}
      onSubmit={async () => {
        setTouched(true);
        if (Object.keys(validateProvider(form)).length) return;
        setBusy(true);
        setError(null);
        try {
          if (editing)
            await mux.settings.replaceSearchProvider(source!.id ?? source!.name, providerInput(form), ifMatch(source!.revision));
          else await mux.settings.createSearchProvider(providerInput(form));
          toast.success(t('common.saved'));
          onSaved();
        } catch (e) {
          setError(e);
          setBusy(false);
        }
      }}
    >
      <div className="form-grid form-grid-2">
        <TextField
          id="sp-name"
          label={t('search.name')}
          value={form.name}
          onChange={(v) => set('name', v)}
          error={fieldError('name')}
          autoFocus
        />
        <SelectField
          id="sp-type"
          label={t('search.type')}
          value={form.providerType}
          onChange={(v) => set('providerType', v)}
          options={providerTypes.map((p) => [p, p] as [string, string])}
          error={fieldError('providerType')}
        />
      </div>
      <TextField
        id="sp-endpoint"
        label={t('search.endpoint')}
        hint={t('search.endpointHint')}
        value={form.endpoint}
        onChange={(v) => set('endpoint', v)}
        error={fieldError('endpoint')}
        placeholder={t('search.defaultEndpoint')}
        mono
      />
      <SecretField
        id="sp-key"
        label={t('search.apiKey')}
        hint={editing ? t('search.apiKeyKeep') : source ? t('search.apiKeyCopy') : t('search.apiKeyHint')}
        value={form.apiKey}
        onChange={(v) => set('apiKey', v)}
        isSet={!!source?.apiKeySet && editing}
        setText={t('search.keySetPlaceholder')}
        notSetText={t('search.keyNotSetPlaceholder')}
        error={fieldError('apiKey')}
      />
      <div className="form-grid form-grid-2">
        <NumberField
          id="sp-timeout"
          label={t('search.timeout')}
          hint={t('search.timeoutHint')}
          value={form.timeoutMs}
          onChange={(v) => set('timeoutMs', v)}
          min={1}
          max={600000}
          step={1000}
          error={fieldError('timeoutMs')}
        />
        <CheckboxField
          id="sp-enabled"
          label={t('search.enabledProvider')}
          checked={form.enabled}
          onChange={(v) => set('enabled', v)}
        />
      </div>
    </FormModal>
  );
}

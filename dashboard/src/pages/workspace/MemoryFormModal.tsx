import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, memoriesApi, type MemoryDto, type MemoryScope } from '../../api';
import { SelectField, TextAreaField, TextField } from '../../components/Fields';
import { useServerFieldErrors } from '../../components/FormField';
import { FormModal } from '../../components/FormModal';
import { useToast } from '../../context/ToastContext';
import { createBody, memoryForm, updateBody, validateMemory, type MemoryForm } from './memoryModel';

/** Add, duplicate (create with a source), or edit a memory. Name and scope are fixed once saved. */
export function MemoryFormModal({
  source,
  mode,
  onClose,
  onSaved,
}: {
  source: MemoryDto | null;
  mode: 'create' | 'edit';
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useTranslation();
  const toast = useToast();
  const editing = mode === 'edit' && source !== null;
  const [form, setForm] = useState<MemoryForm>(() => memoryForm(source, mode === 'create' && source !== null));
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const [touched, setTouched] = useState(false);
  const serverErrors = useServerFieldErrors(error);
  const problem = touched ? validateMemory(form) : null;
  const set = <K extends keyof MemoryForm>(key: K) => (value: MemoryForm[K]) => setForm((f) => ({ ...f, [key]: value }));
  const fieldError = (field: string) =>
    problem?.field === field ? t(problem.key) : serverErrors(field);

  const submit = async () => {
    setTouched(true);
    if (validateMemory(form)) return;
    setBusy(true);
    setError(null);
    try {
      if (editing) await memoriesApi.replace(api, source.id, source.scope, updateBody(form));
      else await memoriesApi.create(api, createBody(form));
      toast.success(t('common.saved'));
      onSaved();
    } catch (e) {
      setError(e);
      setBusy(false);
    }
  };

  return (
    <FormModal
      id="memory-form"
      title={editing ? t('memory.editTitle', { name: source.name }) : t('memory.addTitle')}
      size="lg"
      busy={busy}
      error={error}
      onClose={onClose}
      onSubmit={submit}
    >
      <div className="form-grid form-grid-2">
        <TextField
          id="memory-name"
          label={t('memory.colName')}
          hint={editing ? t('memory.nameFixed') : t('memory.nameHint')}
          value={form.name}
          onChange={set('name')}
          disabled={editing}
          error={fieldError('name')}
          autoFocus={!editing}
        />
        <SelectField
          id="memory-scope"
          label={t('memory.colScope')}
          hint={t('memory.scopeHint')}
          value={form.scope}
          onChange={(v) => set('scope')(v as MemoryScope)}
          disabled={editing}
          options={[
            ['project', t('memory.scopeProject')],
            ['global', t('memory.scopeGlobal')],
          ]}
        />
      </div>
      <TextField
        id="memory-description"
        label={t('memory.colDescription')}
        hint={t('memory.descriptionHint')}
        value={form.description}
        onChange={set('description')}
        error={fieldError('description')}
      />
      <TextAreaField
        id="memory-content"
        label={t('memory.content')}
        value={form.content}
        onChange={set('content')}
        rows={10}
        error={fieldError('content')}
      />
    </FormModal>
  );
}

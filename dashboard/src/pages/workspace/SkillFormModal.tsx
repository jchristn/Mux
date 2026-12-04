import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { mux, type SkillDto } from '../../api';
import { CopyButton } from '../../components/CopyButton';
import { TextAreaField, TextField } from '../../components/Fields';
import { useServerFieldErrors } from '../../components/FormField';
import { FormModal } from '../../components/FormModal';
import { Loading } from '../../components/Spinner';
import { useToast } from '../../context/ToastContext';
import { CategoryField } from './CategoryField';
import { normalizeCategory, skillTemplate, validateSkill } from './skillModel';

/**
 * Write a skill's SKILL.md: create (blank or a duplicate of `source`) or edit. The category is a per-user override
 * stored beside the skill, so it saves through its own route after the body.
 */
export function SkillFormModal({
  source,
  mode,
  categories,
  onClose,
  onSaved,
}: {
  source: SkillDto | null;
  mode: 'create' | 'edit';
  categories: string[];
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useTranslation();
  const toast = useToast();
  const editing = mode === 'edit' && source !== null;
  const [id, setId] = useState(source ? (editing ? source.id : source.id + '-copy') : '');
  const [category, setCategory] = useState(source?.categoryOverridden ? source.category : '');
  const [body, setBody] = useState<string | null>(source ? null : skillTemplate(''));
  const [loadError, setLoadError] = useState<unknown>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const [touched, setTouched] = useState(false);
  const server = useServerFieldErrors(error);

  useEffect(() => {
    if (!source) return;
    let live = true;
    mux.skills.getSkill(source.id).then(
      (s) => live && setBody(s.body ?? ''),
      (e: unknown) => live && setLoadError(e),
    );
    return () => {
      live = false;
    };
  }, [source]);

  const problem = touched && body !== null ? validateSkill(id, body) : null;
  const err = (field: 'id' | 'body', serverField: string) =>
    problem?.field === field ? t(problem.key) : server(serverField);

  const submit = async () => {
    setTouched(true);
    if (body === null || validateSkill(id, body)) return;
    setBusy(true);
    setError(null);
    try {
      const saved = editing ? await mux.skills.replaceSkill(source.id, { body }) : await mux.skills.createSkill({ name: id.trim(), body });
      const wanted = normalizeCategory(category);
      const had = editing && source.categoryOverridden ? source.category : '';
      if (wanted !== had) await mux.skills.setSkillCategory(saved.id, { category: wanted || null });
      toast.success(t('common.saved'));
      onSaved();
    } catch (e) {
      setError(e);
      setBusy(false);
    }
  };

  return (
    <FormModal
      id="skill-form"
      title={editing ? t('skills.editTitle', { name: source.id }) : t('skills.addTitle')}
      size="xl"
      busy={busy || body === null}
      error={error ?? loadError}
      onClose={onClose}
      onSubmit={submit}
      extraFooter={body ? <CopyButton value={body} label={t('skills.body')} /> : null}
    >
      <div className="form-grid form-grid-2">
        <TextField
          id="skill-id"
          label={t('skills.id')}
          hint={editing ? t('skills.idFixed') : t('skills.idHint')}
          value={id}
          onChange={setId}
          disabled={editing}
          mono
          error={err('id', 'name')}
          autoFocus={!editing}
        />
        <CategoryField
          id="skill-category"
          label={t('skills.colCategory')}
          hint={t('skills.categoryHint', { file: source?.fileCategory || t('common.none') })}
          value={category}
          onChange={setCategory}
          placeholder={source?.fileCategory || 'general'}
          categories={categories}
        />
      </div>
      {body === null && !loadError ? (
        <Loading />
      ) : (
        <TextAreaField
          id="skill-body"
          label={t('skills.body')}
          hint={t('skills.bodyHint')}
          value={body ?? ''}
          onChange={setBody}
          rows={20}
          mono
          error={err('body', 'body')}
        />
      )}
    </FormModal>
  );
}

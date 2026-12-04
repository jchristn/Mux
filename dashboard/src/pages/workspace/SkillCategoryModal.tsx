import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { mux, type SkillDto } from '../../api';
import { FormModal } from '../../components/FormModal';
import { useToast } from '../../context/ToastContext';
import { CategoryField } from './CategoryField';
import { normalizeCategory } from './skillModel';

/** Set or clear a skill's category override (kept in skills.json, never written into SKILL.md). */
export function SkillCategoryModal({
  skill,
  categories,
  onClose,
  onSaved,
}: {
  skill: SkillDto;
  categories: string[];
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useTranslation();
  const toast = useToast();
  const [category, setCategory] = useState(skill.categoryOverridden ? skill.category : '');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);

  const save = async (value: string | null) => {
    setBusy(true);
    setError(null);
    try {
      await mux.skills.setSkillCategory(skill.id, { category: value });
      toast.success(t('skills.categorySaved'));
      onSaved();
    } catch (e) {
      setError(e);
      setBusy(false);
    }
  };

  return (
    <FormModal
      id="skill-category"
      title={t('skills.categoryTitle', { name: skill.id })}
      size="sm"
      busy={busy}
      error={error}
      onClose={onClose}
      onSubmit={() => save(normalizeCategory(category) || null)}
      extraFooter={
        skill.categoryOverridden ? (
          <button type="button" className="btn" disabled={busy} onClick={() => void save(null)}>
            {t('skills.clearCategory')}
          </button>
        ) : null
      }
    >
      <CategoryField
        id="skill-category-value"
        label={t('skills.colCategory')}
        hint={t('skills.categoryHint', { file: skill.fileCategory || t('common.none') })}
        value={category}
        onChange={setCategory}
        placeholder={skill.fileCategory}
        categories={categories}
        autoFocus
      />
    </FormModal>
  );
}

import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, skillsApi, type SkillDto } from '../../api';
import { StatePill } from '../../components/Badges';
import { Banner } from '../../components/Banner';
import { CodeBlock } from '../../components/CodeBlock';
import { ErrorBanner } from '../../components/ErrorBanner';
import { Modal } from '../../components/Modal';
import { Loading } from '../../components/Spinner';

/** A skill's facts, validation errors, and SKILL.md source (loaded from the single-skill route). */
export function SkillViewModal({ skill, onClose, onEdit }: { skill: SkillDto; onClose: () => void; onEdit: () => void }) {
  const { t } = useTranslation();
  const [detail, setDetail] = useState<SkillDto | null>(null);
  const [error, setError] = useState<unknown>(null);

  useEffect(() => {
    let live = true;
    skillsApi.get(api, skill.id).then(
      (s) => live && setDetail(s),
      (e: unknown) => live && setError(e),
    );
    return () => {
      live = false;
    };
  }, [skill.id]);

  const s = detail ?? skill;
  return (
    <Modal
      title={s.title || s.id}
      subtitle={<span className="mono">{s.id}</span>}
      size="xl"
      onClose={onClose}
      footer={
        <>
          <button type="button" className="btn btn-primary" onClick={onEdit}>
            {t('common.edit')}
          </button>
          <button type="button" className="btn" onClick={onClose}>
            {t('common.close')}
          </button>
        </>
      }
    >
      <div className="form-stack">
        {!s.valid ? (
          <Banner tone="danger" title={t('skills.invalidTitle')}>
            <ul className="ws-errors">
              {s.errors.map((e) => (
                <li key={e}>{e}</li>
              ))}
            </ul>
          </Banner>
        ) : null}
        <dl className="kv-grid">
          <div className="kv-row">
            <dt>{t('skills.colDescription')}</dt>
            <dd>{s.description}</dd>
          </div>
          <div className="kv-row">
            <dt>{t('skills.colCategory')}</dt>
            <dd>
              <span className="chip">{s.category}</span>{' '}
              {s.categoryOverridden ? <span className="muted small">{t('skills.categoryOverridden')}</span> : null}
            </dd>
          </div>
          <div className="kv-row">
            <dt>{t('skills.colState')}</dt>
            <dd className="chips">
              <StatePill tone={s.enabled ? 'success' : 'neutral'} label={s.enabled ? t('common.enabled') : t('common.disabled')} />
              {s.mutating ? <StatePill tone="warning" label={t('skills.mutating')} title={t('skills.mutatingHint')} /> : null}
            </dd>
          </div>
          <div className="kv-row">
            <dt>{t('skills.colCommands')}</dt>
            <dd>{s.commands}</dd>
          </div>
        </dl>
        {error ? <ErrorBanner error={error} /> : null}
        {!detail && !error ? <Loading /> : null}
        {detail ? <CodeBlock text={detail.body ?? ''} label={t('skills.body')} /> : null}
      </div>
    </Modal>
  );
}

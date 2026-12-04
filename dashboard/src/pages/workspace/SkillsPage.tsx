import { useTranslation } from 'react-i18next';
import { useSearchParams } from 'react-router';
import { PageHeader } from '../../components/PageHeader';
import { usePageTitle } from '../../context/PageTitleContext';
import { SkillPacksPanel } from './SkillPacksPanel';
import { SkillsPanel } from './SkillsPanel';

type Tab = 'skills' | 'packs';

/** Skills mux can use, and the built-in skill packs to install more from. The tab lives in the URL (`?tab=packs`). */
export function SkillsPage() {
  const { t } = useTranslation();
  const [params, setParams] = useSearchParams();
  const tab: Tab = params.get('tab') === 'packs' ? 'packs' : 'skills';
  usePageTitle(tab === 'packs' ? t('skills.packsTitle') : t('skills.title'));

  const select = (next: Tab) => {
    // Each tab keeps its own table state, so switching drops the other tab's query.
    setParams(next === 'packs' ? { tab: 'packs' } : {}, { replace: false });
  };

  return (
    <div className="page">
      <PageHeader title={t('skills.title')} subtitle={t('skills.subtitle')} />
      <div className="tabs" role="tablist" aria-label={t('skills.title')}>
        <button type="button" role="tab" id="tab-skills" aria-selected={tab === 'skills'} aria-controls="panel-skills" onClick={() => select('skills')}>
          {t('skills.tabSkills')}
        </button>
        <button type="button" role="tab" id="tab-packs" aria-selected={tab === 'packs'} aria-controls="panel-packs" onClick={() => select('packs')}>
          {t('skills.tabPacks')}
        </button>
      </div>
      <div role="tabpanel" id={'panel-' + tab} aria-labelledby={'tab-' + tab} className="ws-tabpanel">
        {tab === 'packs' ? <SkillPacksPanel /> : <SkillsPanel />}
      </div>
    </div>
  );
}

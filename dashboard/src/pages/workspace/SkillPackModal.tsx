import { useCallback, useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { mux, type SkillPackDto, type SkillPackResultDto } from '../../api';
import { StatePill } from '../../components/Badges';
import { ConfirmModal } from '../../components/ConfirmModal';
import { ErrorBanner } from '../../components/ErrorBanner';
import { CheckboxField } from '../../components/Fields';
import { Icon } from '../../components/Icon';
import { Modal } from '../../components/Modal';
import { Loading } from '../../components/Spinner';
import { useToast } from '../../context/ToastContext';

type Action = { verb: 'install' | 'uninstall'; skill?: string };

/** One pack's skills, with install and remove per skill and for the whole pack. */
export function SkillPackModal({ packId, onClose, onChanged }: { packId: string; onClose: () => void; onChanged: () => void }) {
  const { t } = useTranslation();
  const toast = useToast();
  const [pack, setPack] = useState<SkillPackDto | null>(null);
  const [error, setError] = useState<unknown>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const [confirm, setConfirm] = useState<Action | null>(null);
  const [force, setForce] = useState(false);

  const load = useCallback(async () => {
    try {
      setPack(await mux.skills.getSkillPack(packId));
      setError(null);
    } catch (e) {
      setError(e);
    }
  }, [packId]);
  useEffect(() => {
    void load();
  }, [load]);

  const report = (verb: Action['verb'], result: SkillPackResultDto) => {
    const count = verb === 'install' ? result.installed.length : result.removed.length;
    const text = verb === 'install' ? t('skills.packInstalledToast', { count }) : t('skills.packRemovedToast', { count });
    if (result.skipped.length) toast.error(text + ' ' + t('skills.packSkipped', { list: result.skipped.join('; ') }));
    else toast.success(text);
  };

  const run = async (action: Action, withForce: boolean) => {
    setBusy(action.skill ?? '*');
    try {
      const result =
        action.verb === 'install'
          ? await mux.skills.installSkillPack(packId, { skill: action.skill ?? null, force: withForce })
          : await mux.skills.uninstallSkillPack(packId, { skill: action.skill ?? null, force: withForce });
      report(action.verb, result);
      onChanged();
      await load();
    } catch (e) {
      toast.error(e);
    } finally {
      setBusy(null);
    }
  };

  const askWhole = (verb: Action['verb']) => {
    setForce(false);
    setConfirm({ verb });
  };

  return (
    <>
      <Modal
        title={pack ? pack.title : packId}
        subtitle={pack ? t('skills.packInstalled', { installed: pack.installedCount, total: pack.skillCount }) : undefined}
        size="xl"
        onClose={onClose}
        footer={
          <>
            <button type="button" className="btn" disabled={!pack || busy !== null || pack.installedCount === 0} onClick={() => askWhole('uninstall')}>
              {t('skills.removeAll')}
            </button>
            <button
              type="button"
              className="btn btn-primary"
              disabled={!pack || busy !== null || pack.installedCount === pack.skillCount}
              onClick={() => askWhole('install')}
            >
              <Icon name="download" size={16} />
              {t('skills.installAll')}
            </button>
            <button type="button" className="btn" onClick={onClose}>
              {t('common.close')}
            </button>
          </>
        }
      >
        {error ? <ErrorBanner error={error} onRetry={load} /> : null}
        {!pack && !error ? <Loading /> : null}
        {pack ? (
          <div className="form-stack">
            <p className="muted">{pack.description}</p>
            <p className="muted small">
              {t('skills.packMeta', { license: pack.license, source: pack.source })}
            </p>
            <ul className="ws-pack-list" data-testid="pack-skills">
              {(pack.skills ?? []).map((s) => (
                <li key={s.id}>
                  <span className="cell-stack ws-grow">
                    <span className="mono cell-title">{s.id}</span>
                    <span className="muted small">{s.description}</span>
                  </span>
                  {s.category ? <span className="chip">{s.category}</span> : null}
                  {s.installed ? <StatePill tone="success" label={t('skills.installed')} /> : null}
                  <button
                    type="button"
                    className={'btn btn-sm' + (s.installed ? '' : ' btn-primary')}
                    disabled={busy !== null}
                    onClick={() => void run({ verb: s.installed ? 'uninstall' : 'install', skill: s.id }, false)}
                  >
                    {s.installed ? t('skills.remove') : t('skills.install')}
                  </button>
                </li>
              ))}
            </ul>
          </div>
        ) : null}
      </Modal>
      {confirm && pack ? (
        <ConfirmModal
          title={confirm.verb === 'install' ? t('skills.installAllTitle', { name: pack.title }) : t('skills.removeAllTitle', { name: pack.title })}
          body={confirm.verb === 'install' ? t('skills.installAllBody') : t('skills.removeAllBody')}
          confirmLabel={confirm.verb === 'install' ? t('skills.installAll') : t('skills.removeAll')}
          danger={confirm.verb === 'uninstall'}
          onClose={() => setConfirm(null)}
          onConfirm={() => run(confirm, force)}
        >
          <CheckboxField
            id="pack-force"
            label={confirm.verb === 'install' ? t('skills.forceInstall') : t('skills.forceRemove')}
            checked={force}
            onChange={setForce}
          />
        </ConfirmModal>
      ) : null}
    </>
  );
}

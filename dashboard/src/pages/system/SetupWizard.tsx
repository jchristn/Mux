import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useNavigate } from 'react-router';
import { api, endpointsApi, settingsApi, type EndpointDto } from '../../api';
import { Banner } from '../../components/Banner';
import { Modal } from '../../components/Modal';
import { useToast } from '../../context/ToastContext';
import { errorText } from '../../lib/errors';
import { EndpointFormModal } from '../endpoints/EndpointFormModal';

type Step = 'welcome' | 'endpoint' | 'check' | 'done';

const SEED_BASE_URL = 'http://localhost:11434'; // check-source: allow-localhost (the 2.x seed; ConfigSeeder.SeedEndpointBaseUrl)

/**
 * The first-run seed endpoint (ollama-local / qwen2.5-coder:7b) exists on every fresh install, so it does not count as
 * configuration when deciding whether to offer setup. Mirrors `ConfigSeeder.IsSeedEndpoint`.
 */
export function isSeedEndpoint(e: EndpointDto): boolean {
  return (
    e.name === 'ollama-local' &&
    e.adapterType === 'ollama' &&
    e.model === 'qwen2.5-coder:7b' &&
    (e.baseUrl ?? '').replace(/\/+$/, '').toLowerCase() === SEED_BASE_URL
  );
}

/** Offer setup once per server when it was never completed and no endpoint names a usable model. */
export function useSetupAutoStart(signedIn: boolean, open: () => void): void {
  const asked = useRef(false);
  useEffect(() => {
    if (!signedIn || asked.current) return;
    asked.current = true;
    void (async () => {
      try {
        const fields = await settingsApi.fields(api);
        if (fields.fields.find((f) => f.path === 'setupCompleted')?.value === true) return;
        const page = await endpointsApi.list(api, { pageSize: 100 });
        if (!page.items.some((e) => e.model?.trim() && !isSeedEndpoint(e))) open();
      } catch {
        // Setup stays available from the sidebar.
      }
    })();
  }, [signedIn, open]);
}

/** Welcome, connect a model, check it answers, then open chat. Relaunchable from the sidebar. */
export function SetupWizard({ onClose }: { onClose: () => void }) {
  const { t } = useTranslation();
  const toast = useToast();
  const navigate = useNavigate();
  const [step, setStep] = useState<Step>('welcome');
  const [endpoint, setEndpoint] = useState<EndpointDto | null>(null);
  const [check, setCheck] = useState<{ ok: boolean; error: string } | null>(null);

  const markComplete = async () => {
    try {
      await settingsApi.patch(api, { setupCompleted: true });
    } catch (e) {
      const text = errorText(e);
      toast.error(t('setup.savedState', { error: t(text.key, text.values) }));
    }
  };

  const runCheck = async (target: EndpointDto) => {
    setStep('check');
    setCheck(null);
    try {
      const reply = await endpointsApi.load(api, target.id!);
      setCheck({ ok: reply.ok, error: reply.error ?? '' });
      if (reply.ok) await markComplete();
    } catch (e) {
      const text = errorText(e);
      setCheck({ ok: false, error: t(text.key, text.values) });
    }
  };

  if (step === 'endpoint') {
    return (
      <EndpointFormModal
        source={endpoint}
        mode={endpoint ? 'edit' : 'create'}
        makeDefault
        onClose={onClose}
        onSaved={(saved) => {
          setEndpoint(saved);
          void runCheck(saved);
        }}
      />
    );
  }

  if (step === 'welcome') {
    return (
      <Modal
        title={t('setup.welcomeTitle')}
        onClose={onClose}
        footer={
          <>
            <button
              type="button"
              className="btn"
              onClick={async () => {
                await markComplete();
                onClose();
              }}
            >
              {t('setup.skip')}
            </button>
            <button type="button" className="btn btn-primary" onClick={() => setStep('endpoint')} data-autofocus>
              {t('setup.start')}
            </button>
          </>
        }
      >
        <div className="form-stack" data-testid="setup-welcome">
          <p>{t('setup.welcomeBody')}</p>
          <ol className="steps">
            <li>{t('setup.stepEndpoint')}</li>
            <li>{t('setup.stepCheck')}</li>
            <li>{t('setup.stepChat')}</li>
          </ol>
        </div>
      </Modal>
    );
  }

  const name = endpoint?.name ?? '';
  return (
    <Modal
      title={t('setup.title')}
      onClose={onClose}
      footer={
        check && !check.ok ? (
          <>
            <button type="button" className="btn" onClick={() => setStep('endpoint')}>
              {t('setup.editEndpoint')}
            </button>
            <button type="button" className="btn btn-primary" onClick={() => endpoint && void runCheck(endpoint)}>
              {t('setup.tryAgain')}
            </button>
          </>
        ) : check?.ok ? (
          <>
            <button type="button" className="btn" onClick={onClose}>
              {t('common.close')}
            </button>
            <button
              type="button"
              className="btn btn-primary"
              onClick={() => {
                onClose();
                navigate('/chat');
              }}
              data-autofocus
            >
              {t('setup.openChat')}
            </button>
          </>
        ) : undefined
      }
    >
      <div className="form-stack" data-testid="setup-check">
        {!check ? <p>{t('setup.checking', { name })}</p> : null}
        {check?.ok ? (
          <>
            <Banner tone="success">{t('setup.checkOk', { name })}</Banner>
            <p className="muted small">{t('setup.done')}</p>
          </>
        ) : null}
        {check && !check.ok ? (
          <Banner tone="danger" title={t('setup.checkFailed', { name, error: check.error })}>
            {t('setup.checkFailedHint')}
          </Banner>
        ) : null}
      </div>
    </Modal>
  );
}

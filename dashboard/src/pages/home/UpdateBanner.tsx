import { useCallback, useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { mux, type UpdateCheckResult } from '../../api';
import { Banner } from '../../components/Banner';
import { updateNotice } from './updateModel';

/**
 * The Home page's update notice: a banner when the server's last check (`GET /v3.0/api/update`, no network) found a
 * newer release, and a Check for updates button that asks the server to check now. It never installs.
 */
export function UpdateBanner() {
  const { t } = useTranslation();
  const [status, setStatus] = useState<UpdateCheckResult | null>(null);
  const [checked, setChecked] = useState(false);
  const [checking, setChecking] = useState(false);

  useEffect(() => {
    let live = true;
    mux.health
      .getUpdate()
      .then((s) => live && setStatus(s))
      .catch(() => undefined);
    return () => {
      live = false;
    };
  }, []);

  const checkNow = useCallback(async () => {
    setChecking(true);
    try {
      setStatus(await mux.health.getUpdate({ refresh: true }));
    } catch {
      // The banner stays as it was; the check can be retried.
    } finally {
      setChecking(false);
      setChecked(true);
    }
  }, []);

  const notice = updateNotice(status);
  const button = (
    <button
      type="button"
      className="btn btn-sm"
      onClick={() => void checkNow()}
      disabled={checking}
      data-testid="update-check"
    >
      {checking ? t('home.updateChecking') : t('home.updateCheck')}
    </button>
  );

  if (!notice || (notice.kind !== 'available' && !checked)) {
    return <div className="update-check">{button}</div>;
  }

  return (
    <div data-testid="update-banner">
      <Banner
        tone={notice.kind === 'available' ? 'info' : notice.kind === 'failed' ? 'warning' : 'success'}
        title={notice.kind === 'available' ? t('home.updateTitle') : undefined}
      >
        <span>{t(notice.bodyKey, notice.values)}</span>
        {notice.howKey ? <span> {t(notice.howKey, notice.howValues)}</span> : null}
        <span className="update-actions">
          {notice.url ? (
            <a className="btn btn-sm" href={notice.url} target="_blank" rel="noreferrer">
              {t('home.updateOpenRelease')}
            </a>
          ) : null}
          {button}
        </span>
      </Banner>
    </div>
  );
}

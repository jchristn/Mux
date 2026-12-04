import { useTranslation } from 'react-i18next';
import { errorText } from '../lib/errors';
import { Icon } from './Icon';

/**
 * A localized error (the server's `code` translated, with its `detailCode` and `args` when known), the server's
 * detail, the request id for support, and optional retry and dismiss buttons.
 */
export function ErrorBanner({
  error,
  onRetry,
  onDismiss,
  title,
}: {
  error: unknown;
  onRetry?: () => void;
  onDismiss?: () => void;
  title?: string;
}) {
  const { t } = useTranslation();
  const text = errorText(error);
  const message = t(text.key, text.values);
  const detail = text.detailKey ? t(text.detailKey, text.values) : null;
  return (
    <div className="banner banner-danger" role="alert">
      <Icon name="alert" />
      <div className="banner-body">
        <span className="banner-title">{title ?? message}</span>
        {title ? <span>{message}</span> : null}
        {detail ? <span className="small">{detail}</span> : null}
        {!detail && text.key === 'errors.generic' && text.detail ? <span className="small">{text.detail}</span> : null}
        {text.requestId ? <span className="small muted">{t('errors.requestId', { id: text.requestId })}</span> : null}
        {onRetry ? (
          <div>
            <button type="button" className="btn btn-sm" onClick={onRetry}>
              <Icon name="refresh" size={14} />
              {t('common.retry')}
            </button>
          </div>
        ) : null}
      </div>
      {onDismiss ? (
        <button
          type="button"
          className="icon-btn sm banner-dismiss"
          onClick={onDismiss}
          aria-label={t('common.dismiss')}
          title={t('common.dismiss')}
        >
          <Icon name="x" size={14} />
        </button>
      ) : null}
    </div>
  );
}

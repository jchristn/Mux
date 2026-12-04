import { useState, type FormEvent } from 'react';
import { useTranslation } from 'react-i18next';
import { Navigate, useLocation, useNavigate } from 'react-router';
import { ApiError } from '../../api';
import { Banner } from '../../components/Banner';
import { ErrorBanner } from '../../components/ErrorBanner';
import { FormField } from '../../components/FormField';
import { LanguageSelector } from '../../components/LanguageSelector';
import { Logo } from '../../components/Logo';
import { PasswordInput } from '../../components/PasswordInput';
import { ThemeToggle } from '../../components/ThemeToggle';
import { useAuth } from '../../context/AuthContext';
import { usePageTitle } from '../../context/PageTitleContext';
import { serverUrl } from '../../lib/basePath';

/** Sign in with the server's API key (AUTH-1). Relayed pages never need it; they explain the refusal instead. */
export function LoginPage() {
  const { t } = useTranslation();
  const { status, signIn, expired, relayed } = useAuth();
  const navigate = useNavigate();
  const location = useLocation();
  const [key, setKey] = useState('');
  const [touched, setTouched] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  usePageTitle(t('auth.title'));
  const from = (location.state as { from?: string } | null)?.from ?? '/';

  if (status === 'authenticated') return <Navigate to={from} replace />;

  const missing = touched && !key.trim() ? t('auth.keyRequired') : null;
  const rejected = error instanceof ApiError && error.status === 401;

  const submit = async (event: FormEvent) => {
    event.preventDefault();
    setTouched(true);
    if (!key.trim()) return;
    setBusy(true);
    setError(null);
    try {
      await signIn(key);
      setKey('');
      navigate(from, { replace: true });
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  };

  return (
    <div className="auth-page">
      <div className="auth-utility">
        <LanguageSelector />
        <ThemeToggle />
      </div>
      <main className="auth-main">
        <div className="auth-card">
          <div className="auth-brand">
            <span className="auth-wordmark">
              <Logo className="auth-logo" green />
            </span>
          </div>
          <div className="auth-heading">
            <h1>{relayed ? t('auth.relayedTitle') : t('auth.title')}</h1>
            <p>{relayed ? t('auth.relayedBody') : t('auth.subtitle')}</p>
          </div>
          <p className="small muted" data-testid="login-server">
            {t('auth.server')} <span className="mono">{serverUrl()}</span>
          </p>
          {expired ? <Banner tone="warning">{t('auth.expired')}</Banner> : null}
          {relayed ? null : (
            <form className="form" onSubmit={submit} noValidate>
              {error && !rejected ? <ErrorBanner error={error} /> : null}
              <FormField
                id="login-key"
                label={t('auth.apiKey')}
                error={missing ?? (rejected ? t('auth.rejected') : null)}
                hint={t('auth.apiKeyHint')}
              >
                <PasswordInput
                  id="login-key"
                  value={key}
                  autoComplete="off"
                  spellCheck={false}
                  autoFocus
                  aria-invalid={!!missing || rejected}
                  aria-describedby="login-key-msg"
                  onChange={(e) => setKey(e.target.value)}
                  onBlur={() => setTouched(true)}
                />
              </FormField>
              <button type="submit" className="btn btn-primary btn-block" disabled={busy}>
                {busy ? t('auth.signingIn') : t('auth.submit')}
              </button>
            </form>
          )}
        </div>
      </main>
    </div>
  );
}

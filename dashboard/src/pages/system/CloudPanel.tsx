import { useCallback, useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import {
  api,
  cloudApi,
  settingsApi,
  type CloudStatus,
  type SettingsFieldInfo,
  type SettingsUpdateResponse,
} from '../../api';
import { StatePill } from '../../components/Badges';
import { Banner } from '../../components/Banner';
import { ConfirmModal } from '../../components/ConfirmModal';
import { CopyableId, CopyButton } from '../../components/CopyButton';
import { ErrorBanner } from '../../components/ErrorBanner';
import { TextField } from '../../components/Fields';
import { FormField } from '../../components/FormField';
import { FormModal } from '../../components/FormModal';
import { PasswordInput } from '../../components/PasswordInput';
import { Loading } from '../../components/Spinner';
import { useAuth } from '../../context/AuthContext';
import { useToast } from '../../context/ToastContext';
import { useLocale } from '../../i18n/runtime';
import { formatRelativeTime } from '../../lib/format';
import { REMOTE_APPROVAL_PATH } from './settingsModel';

/** Catalog keys for the server's cloud state keys (`CloudStateKeys`); unknown keys show the server's label. */
const STATE_KEYS: Record<string, string> = {
  not_signed_in: 'cloud.stateNotSignedIn',
  off: 'cloud.stateOff',
  connecting: 'cloud.stateConnecting',
  connected: 'cloud.stateConnected',
  reconnecting: 'cloud.stateReconnecting',
  signed_out: 'cloud.stateSignedOut',
  removed: 'cloud.stateRemoved',
};

/** Catalog keys for the server's reason codes (`CloudReasonCodes`); unknown codes show the server's text. */
const REASON_KEYS: Record<string, string> = {
  not_signed_in: 'cloud.reasonNotSignedIn',
  turned_off: 'cloud.reasonTurnedOff',
  agent_not_running: 'cloud.reasonAgentNotRunning',
  another_process: 'cloud.reasonAnotherProcess',
  not_hosted_here: 'cloud.reasonNotHostedHere',
  clock_skew: 'cloud.reasonClockSkew',
  credential_rejected: 'cloud.reasonCredentialRejected',
  removed: 'cloud.reasonRemoved',
  upgrade_required: 'cloud.reasonUpgradeRequired',
  unreachable: 'cloud.reasonUnreachable',
  connection_dropped: 'cloud.reasonConnectionDropped',
  heartbeat_timeout: 'cloud.reasonHeartbeatTimeout',
  replaced: 'cloud.reasonReplaced',
  server_restarting: 'cloud.reasonServerRestarting',
  rate_limited: 'cloud.reasonRateLimited',
  handshake_rejected: 'cloud.reasonHandshakeRejected',
};

const TONES: Record<string, 'success' | 'warning' | 'danger' | 'info' | 'neutral'> = {
  connected: 'success',
  connecting: 'info',
  reconnecting: 'warning',
  removed: 'danger',
};

const signedIn = (s: CloudStatus) => !!s.machineId;

/**
 * Mux Cloud on the Settings page: connection status, sign in and out (loopback callers only; the server refuses a
 * relayed sign-in and its error is shown as is), and the remote tool approval switch, the one remote-specific
 * control (the parity rule).
 */
export function CloudPanel({
  fields,
  disabled,
  onSettingsChanged,
}: {
  fields: SettingsFieldInfo[];
  disabled: boolean;
  onSettingsChanged: (response: SettingsUpdateResponse) => void;
}) {
  const { t } = useTranslation();
  const locale = useLocale();
  const toast = useToast();
  const { relayed } = useAuth();
  const [status, setStatus] = useState<CloudStatus | null>(null);
  const [error, setError] = useState<unknown>(null);
  const [signingIn, setSigningIn] = useState(false);
  const [confirmSignOut, setConfirmSignOut] = useState(false);
  const [savingApproval, setSavingApproval] = useState(false);

  const load = useCallback(async () => {
    try {
      setStatus(await cloudApi.status(api));
      setError(null);
    } catch (e) {
      setError(e);
    }
  }, []);

  useEffect(() => {
    void load();
    const timer = window.setInterval(() => void load(), 5000);
    return () => window.clearInterval(timer);
  }, [load]);

  const approval = fields.find((f) => f.path === REMOTE_APPROVAL_PATH);
  const setApproval = async (allow: boolean) => {
    setSavingApproval(true);
    try {
      onSettingsChanged(await settingsApi.patch(api, { cloud: { allowRemoteToolApproval: allow } }));
      toast.success(allow ? t('cloud.approvalOn') : t('cloud.approvalOff'));
      void load();
    } catch (e) {
      toast.error(e);
    } finally {
      setSavingApproval(false);
    }
  };

  if (!status && !error) return <Loading />;

  const stateLabel = status
    ? t(STATE_KEYS[status.stateKey] ?? 'cloud.stateUnknown', { defaultValue: status.stateLabel })
    : '';
  const reason =
    status?.reasonCode && REASON_KEYS[status.reasonCode] ? t(REASON_KEYS[status.reasonCode]) : status?.reason;

  return (
    <div className="form-stack" data-testid="cloud-panel">
      <section className="panel form-stack" aria-labelledby="cloud-status-title">
        <div className="panel-head">
          <div>
            <h2 id="cloud-status-title" className="section-title">
              {t('cloud.title')}
            </h2>
            <p className="muted small">{t('cloud.subtitle')}</p>
          </div>
          {status ? (
            <div className="row">
              {signedIn(status) ? (
                <button type="button" className="btn" disabled={disabled} onClick={() => setConfirmSignOut(true)}>
                  {t('cloud.signOut')}
                </button>
              ) : (
                <button
                  type="button"
                  className="btn btn-primary"
                  disabled={disabled}
                  onClick={() => setSigningIn(true)}
                >
                  {t('cloud.signIn')}
                </button>
              )}
            </div>
          ) : null}
        </div>
        {error ? <ErrorBanner error={error} onRetry={load} /> : null}
        {status ? (
          <dl className="kv-grid" data-testid="cloud-status">
            <div className="kv-row">
              <dt>{t('cloud.state')}</dt>
              <dd>
                <StatePill tone={TONES[status.stateKey] ?? 'neutral'} label={stateLabel} />
              </dd>
            </div>
            {reason && status.stateKey !== 'connected' ? (
              <div className="kv-row">
                <dt>{t('cloud.reason')}</dt>
                <dd>{reason}</dd>
              </div>
            ) : null}
            <div className="kv-row">
              <dt>{t('cloud.server')}</dt>
              <dd className="mono copyable">
                <span className="truncate">{status.serverUrl}</span>
                {status.serverUrl ? <CopyButton value={status.serverUrl} label={t('cloud.server')} /> : null}
              </dd>
            </div>
            {signedIn(status) ? (
              <>
                <div className="kv-row">
                  <dt>{t('cloud.account')}</dt>
                  <dd>{status.accountEmail}</dd>
                </div>
                <div className="kv-row">
                  <dt>{t('cloud.machineId')}</dt>
                  <dd>
                    <CopyableId value={status.machineId} />
                  </dd>
                </div>
              </>
            ) : null}
            <div className="kv-row">
              <dt>{t('cloud.machineName')}</dt>
              <dd>{status.machineName}</dd>
            </div>
            {status.connectedUtc ? (
              <div className="kv-row">
                <dt>{t('cloud.connectedSince')}</dt>
                <dd title={status.connectedUtc}>{formatRelativeTime(locale, status.connectedUtc)}</dd>
              </div>
            ) : null}
            {!status.hostedHere ? (
              <div className="kv-row">
                <dt>{t('cloud.tunnel')}</dt>
                <dd>{t('cloud.notHostedHere')}</dd>
              </div>
            ) : null}
          </dl>
        ) : null}
        {relayed ? <Banner tone="info">{t('cloud.relayedNote')}</Banner> : null}
      </section>

      <section className="panel form-stack" aria-labelledby="cloud-approval-title" data-testid="remote-approval">
        <h2 id="cloud-approval-title" className="section-title">
          {t('cloud.approvalTitle')}
        </h2>
        <p className="muted small">{t('cloud.approvalBody')}</p>
        {approval ? (
          <>
            <label className="checkbox">
              <input
                type="checkbox"
                checked={approval.value === true}
                disabled={disabled || savingApproval || approval.envOverridden}
                onChange={(e) => void setApproval(e.target.checked)}
              />
              <span>{t('cloud.approvalSwitch')}</span>
            </label>
            {approval.envOverridden && approval.environmentVariable ? (
              <span className="field-hint">{t('settings.envHint', { name: approval.environmentVariable })}</span>
            ) : null}
          </>
        ) : null}
      </section>

      {signingIn && status ? (
        <SignInModal
          status={status}
          onClose={() => setSigningIn(false)}
          onDone={(next) => {
            setStatus(next);
            setSigningIn(false);
            toast.success(t('cloud.signedIn'));
          }}
        />
      ) : null}
      {confirmSignOut ? (
        <ConfirmModal
          title={t('cloud.signOutTitle')}
          body={relayed ? t('cloud.signOutBodyRelayed') : t('cloud.signOutBody')}
          confirmLabel={t('cloud.signOut')}
          danger
          onClose={() => setConfirmSignOut(false)}
          onConfirm={async () => {
            setStatus(await cloudApi.logout(api));
            toast.success(t('cloud.signedOut'));
          }}
        />
      ) : null}
    </div>
  );
}

function SignInModal({
  status,
  onClose,
  onDone,
}: {
  status: CloudStatus;
  onClose: () => void;
  onDone: (status: CloudStatus) => void;
}) {
  const { t } = useTranslation();
  const [email, setEmail] = useState(status.accountEmail);
  const [password, setPassword] = useState('');
  const [serverUrl, setServerUrl] = useState(status.serverUrl);
  const [machineName, setMachineName] = useState(status.machineName);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const [touched, setTouched] = useState(false);
  const missingEmail = touched && !email.trim();
  const missingPassword = touched && !password;

  return (
    <FormModal
      id="cloud-sign-in"
      title={t('cloud.signInTitle')}
      subtitle={t('cloud.signInSubtitle')}
      busy={busy}
      error={error}
      submitLabel={t('cloud.signIn')}
      onClose={onClose}
      onSubmit={async () => {
        setTouched(true);
        if (!email.trim() || !password) return;
        setBusy(true);
        setError(null);
        try {
          onDone(
            await cloudApi.login(api, {
              email: email.trim(),
              password,
              serverUrl: serverUrl.trim() || undefined,
              machineName: machineName.trim() || undefined,
            }),
          );
        } catch (e) {
          setError(e);
          setBusy(false);
        }
      }}
    >
      <TextField
        id="cloud-email"
        label={t('cloud.email')}
        value={email}
        onChange={setEmail}
        error={missingEmail ? t('errors.detail.Required') : null}
        autoFocus
      />
      <FormField
        id="cloud-password"
        label={t('cloud.password')}
        hint={t('cloud.passwordHint')}
        error={missingPassword ? t('errors.detail.Required') : null}
      >
        <PasswordInput
          id="cloud-password"
          autoComplete="current-password"
          value={password}
          aria-invalid={missingPassword}
          aria-describedby="cloud-password-msg"
          onChange={(e) => setPassword(e.target.value)}
        />
      </FormField>
      <TextField
        id="cloud-server"
        label={t('cloud.server')}
        hint={t('cloud.serverHint')}
        value={serverUrl}
        onChange={setServerUrl}
        mono
      />
      <TextField
        id="cloud-machine-name"
        label={t('cloud.machineName')}
        hint={t('cloud.machineNameHint')}
        value={machineName}
        onChange={setMachineName}
      />
    </FormModal>
  );
}

import { useCallback, useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { mux, type ProcessDto, type ProcessOutputDto } from '../../api';
import { StatePill } from '../../components/Badges';
import { CopyButton } from '../../components/CopyButton';
import { ErrorBanner } from '../../components/ErrorBanner';
import { Icon } from '../../components/Icon';
import { Modal } from '../../components/Modal';
import { Loading } from '../../components/Spinner';
import { useToast } from '../../context/ToastContext';
import { useLocale } from '../../i18n/runtime';
import { formatDateTime } from '../../lib/format';

const POLL_MS = 2000;

/** A process's details and its recent output, refreshed every two seconds while it runs. */
export function ProcessOutputModal({
  process: p,
  onClose,
  onStopped,
}: {
  process: ProcessDto;
  onClose: () => void;
  onStopped: () => void;
}) {
  const { t } = useTranslation();
  const locale = useLocale();
  const toast = useToast();
  const [output, setOutput] = useState<ProcessOutputDto | null>(null);
  const [error, setError] = useState<unknown>(null);
  const [stopping, setStopping] = useState(false);

  const load = useCallback(async () => {
    try {
      setOutput(await mux.runs.getProcessOutput(p.id, { chars: 20000 }));
      setError(null);
    } catch (e) {
      setError(e);
    }
  }, [p.id]);

  const running = output ? output.running : p.running;
  useEffect(() => {
    void load();
    if (!running) return;
    const timer = setInterval(() => void load(), POLL_MS);
    return () => clearInterval(timer);
  }, [load, running]);

  const stop = async () => {
    setStopping(true);
    try {
      setOutput(await mux.runs.stopProcess(p.id));
      toast.success(t('processes.stopped', { name: p.name }));
      onStopped();
    } catch (e) {
      toast.error(e);
    } finally {
      setStopping(false);
    }
  };

  return (
    <Modal
      title={p.name}
      subtitle={<span className="mono">{p.id}</span>}
      size="xl"
      onClose={onClose}
      footer={
        <>
          {running ? (
            <button type="button" className="btn btn-danger" onClick={stop} disabled={stopping}>
              <Icon name="stop" size={16} />
              {t('processes.stop')}
            </button>
          ) : null}
          <button type="button" className="btn" onClick={() => void load()}>
            <Icon name="refresh" size={16} />
            {t('common.refresh')}
          </button>
          <button type="button" className="btn" onClick={onClose}>
            {t('common.close')}
          </button>
        </>
      }
    >
      <div className="form-stack">
        <dl className="kv-grid">
          <div className="kv-row">
            <dt>{t('processes.colCommand')}</dt>
            <dd className="mono">{p.command}</dd>
          </div>
          <div className="kv-row">
            <dt>{t('processes.colDirectory')}</dt>
            <dd className="mono">{p.workingDirectory}</dd>
          </div>
          <div className="kv-row">
            <dt>{t('processes.colState')}</dt>
            <dd>
              {running ? (
                <StatePill tone="success" label={t('processes.running')} />
              ) : (
                <StatePill
                  tone={output?.exitCode === 0 ? 'neutral' : 'danger'}
                  label={t('processes.exited', { code: output?.exitCode ?? p.exitCode ?? '-' })}
                />
              )}
            </dd>
          </div>
          <div className="kv-row">
            <dt>{t('processes.colPid')}</dt>
            <dd className="mono">{p.processId}</dd>
          </div>
          <div className="kv-row">
            <dt>{t('processes.colStarted')}</dt>
            <dd>{formatDateTime(locale, p.startedUtc)}</dd>
          </div>
        </dl>
        <div className="ws-output-head">
          <h3 className="section-title">{t('processes.output')}</h3>
          {output?.text ? <CopyButton value={output.text} label={t('processes.output')} /> : null}
        </div>
        {error ? <ErrorBanner error={error} onRetry={load} /> : null}
        {!output && !error ? <Loading /> : null}
        {output ? (
          output.text ? (
            <pre className="ws-pre ws-output" data-testid="process-output">
              {output.text}
            </pre>
          ) : (
            <p className="muted">{t('processes.noOutput')}</p>
          )
        ) : null}
      </div>
    </Modal>
  );
}

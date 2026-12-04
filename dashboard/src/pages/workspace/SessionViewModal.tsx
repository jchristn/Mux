import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, sessionsApi, type SessionMessageDto, type SessionTranscriptDto, type SessionSummaryDto } from '../../api';
import { StatePill } from '../../components/Badges';
import { CopyableId } from '../../components/CopyButton';
import { ErrorBanner } from '../../components/ErrorBanner';
import { Icon } from '../../components/Icon';
import { Markdown } from '../../components/Markdown';
import { Modal } from '../../components/Modal';
import { Loading } from '../../components/Spinner';
import { useLocale } from '../../i18n/runtime';
import { formatDateTime } from '../../lib/format';

const ROLE_TONE: Record<string, 'accent' | 'info' | 'neutral' | 'warning'> = {
  user: 'accent',
  assistant: 'info',
  tool: 'neutral',
  system: 'warning',
};

const ROLE_KEY: Record<string, string> = {
  user: 'sessions.roleUser',
  assistant: 'sessions.roleAssistant',
  tool: 'sessions.roleTool',
  system: 'sessions.roleSystem',
};

/** A saved session's details and read-only transcript. */
export function SessionViewModal({
  session,
  onClose,
  onEdit,
  onOpenInChat,
  onExport,
}: {
  session: SessionSummaryDto;
  onClose: () => void;
  onEdit: () => void;
  onOpenInChat: () => void;
  onExport: (format: 'md' | 'html') => void;
}) {
  const { t } = useTranslation();
  const locale = useLocale();
  const [detail, setDetail] = useState<SessionTranscriptDto | null>(null);
  const [error, setError] = useState<unknown>(null);
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    let live = true;
    setError(null);
    sessionsApi.get(api, session.id).then(
      (d) => live && setDetail(d),
      (e: unknown) => live && setError(e),
    );
    return () => {
      live = false;
    };
  }, [session.id, attempt]);

  return (
    <Modal
      title={session.title || session.id}
      subtitle={<CopyableId value={session.id} label={t('common.id')} />}
      size="xl"
      onClose={onClose}
      footer={
        <>
          <button type="button" className="btn" onClick={() => onExport('md')}>
            <Icon name="download" size={16} />
            {t('sessions.exportMarkdown')}
          </button>
          <button type="button" className="btn" onClick={onEdit}>
            {t('common.edit')}
          </button>
          <button type="button" className="btn btn-primary" onClick={onOpenInChat}>
            <Icon name="messages" size={16} />
            {t('sessions.openInChat')}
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
            <dt>{t('sessions.colModel')}</dt>
            <dd className="mono">{[session.endpointName, session.model].filter(Boolean).join(' / ')}</dd>
          </div>
          <div className="kv-row">
            <dt>{t('sessions.colDirectory')}</dt>
            <dd className="mono">{session.workingDirectory || t('common.none')}</dd>
          </div>
          <div className="kv-row">
            <dt>{t('sessions.colCreated')}</dt>
            <dd>{formatDateTime(locale, session.createdUtc)}</dd>
          </div>
          <div className="kv-row">
            <dt>{t('sessions.colUpdated')}</dt>
            <dd>{formatDateTime(locale, session.updatedUtc)}</dd>
          </div>
          <div className="kv-row">
            <dt>{t('sessions.colLabels')}</dt>
            <dd className="chips">
              {[...(session.labels ?? []), ...(session.tags ?? []).map((g) => g.key + ': ' + g.value)].map((x) => (
                <span key={x} className="chip">
                  {x}
                </span>
              ))}
            </dd>
          </div>
        </dl>
        <h3 className="section-title">{t('sessions.transcript')}</h3>
        {error ? <ErrorBanner error={error} onRetry={() => setAttempt((n) => n + 1)} /> : null}
        {!detail && !error ? <Loading /> : null}
        {detail ? (
          detail.messages.length ? (
            <ol className="ws-transcript" data-testid="session-transcript">
              {detail.messages.map((m, i) => (
                <TranscriptMessage key={i} message={m} />
              ))}
            </ol>
          ) : (
            <p className="muted">{t('sessions.noMessages')}</p>
          )
        ) : null}
      </div>
    </Modal>
  );
}

function TranscriptMessage({ message: m }: { message: SessionMessageDto }) {
  const { t } = useTranslation();
  const role = ['user', 'assistant', 'tool', 'system'].includes(m.role) ? m.role : 'system';
  return (
    <li className={'ws-message ws-message-' + role}>
      <div className="ws-message-head">
        <StatePill tone={ROLE_TONE[role]} label={t(ROLE_KEY[role])} />
        {m.toolCallId ? <span className="muted small mono">{m.toolCallId}</span> : null}
      </div>
      {m.reasoning ? (
        <details className="ws-reasoning">
          <summary>{t('sessions.reasoning')}</summary>
          <pre className="ws-pre">{m.reasoning}</pre>
        </details>
      ) : null}
      {m.content ? role === 'tool' ? <pre className="ws-pre">{m.content}</pre> : <Markdown source={m.content} /> : null}
      {(m.toolCalls ?? []).map((call, i) => (
        <details key={call.id ?? i} className="ws-toolcall">
          <summary>
            <Icon name="tool" size={14} />
            <span className="mono">{call.name}</span>
          </summary>
          <pre className="ws-pre">{call.arguments}</pre>
        </details>
      ))}
    </li>
  );
}

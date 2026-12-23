import { useEffect, useRef, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { Banner } from '../../components/Banner';
import { Collapsible } from '../../components/Collapsible';
import { CopyButton } from '../../components/CopyButton';
import { Icon } from '../../components/Icon';
import { Markdown } from '../../components/Markdown';
import { useLocale } from '../../i18n/runtime';
import { errorText } from '../../lib/errors';
import { formatDuration, formatNumber } from '../../lib/format';
import { ApiError } from '../../api';
import { ApprovalCard, type Decision } from './ApprovalCard';
import type { ChatItem } from './chatModel';
import { lastUserIndex } from './retry';
import { AskUserCard, PlanCard, TaskPlanCard, type Answer } from './InteractionCards';
import { ToolCallCard } from './ToolCallCard';

export interface TranscriptHandlers {
  onDecide: (item: Extract<ChatItem, { kind: 'approval' }>, decision: Decision) => void;
  onAnswer: (item: Extract<ChatItem, { kind: 'question' }>, answer: Answer) => void;
  onAcceptPlan: (item: Extract<ChatItem, { kind: 'plan' }>) => void;
  onRevisePlan: (item: Extract<ChatItem, { kind: 'plan' }>) => void;
  onRetry: () => void;
  /** Retry the last turn: restore its files and the conversation to before it, then run it again. */
  onRetryTurn: () => void;
}

/** The conversation: user and assistant turns, tool calls, and the cards that ask the user something. */
export function Transcript({
  items,
  busy,
  ownRunId,
  approvalsAllowed,
  empty,
  handlers,
}: {
  items: ChatItem[];
  busy: boolean;
  ownRunId: string;
  approvalsAllowed: boolean;
  empty: ReactNode;
  handlers: TranscriptHandlers;
}) {
  const { t } = useTranslation();
  const locale = useLocale();
  const scroller = useRef<HTMLDivElement>(null);
  const pinned = useRef(true);

  // Follow new output while the reader is at the bottom; leave them where they are if they scrolled up.
  useEffect(() => {
    const el = scroller.current;
    if (el && pinned.current) el.scrollTop = el.scrollHeight;
  }, [items]);

  const lastError = [...items].reverse().find((i) => i.kind === 'error');
  const lastUser = lastUserIndex(items);
  return (
    <div
      className="chat-transcript"
      ref={scroller}
      onScroll={(e) => {
        const el = e.currentTarget;
        pinned.current = el.scrollHeight - el.scrollTop - el.clientHeight < 48;
      }}
      role="log"
      aria-live="polite"
      aria-busy={busy}
      data-testid="chat-transcript"
    >
      <div className="chat-column">
        {items.length === 0 ? empty : null}
        {items.map((item, index) => {
          switch (item.kind) {
            case 'user':
              return (
                <div key={item.id} className="chat-msg chat-user" data-testid="chat-user">
                  <div className="chat-bubble">
                    {item.steering ? (
                      <div className="muted small" data-testid="chat-steering-label">
                        {t('chat.steeringLabel')}
                      </div>
                    ) : null}
                    {item.files?.length ? (
                      <div className="chips">
                        {item.files.map((f) => (
                          <span key={f} className="chip">
                            <Icon name="file" size={12} /> {f}
                          </span>
                        ))}
                      </div>
                    ) : null}
                    <div className="chat-user-text">{item.text}</div>
                  </div>
                  {index === lastUser && !busy ? (
                    <div className="chat-meta muted small">
                      <button
                        type="button"
                        className="btn btn-sm btn-ghost"
                        title={t('chat.retryTurnTitle')}
                        onClick={handlers.onRetryTurn}
                        data-testid="chat-retry-turn"
                      >
                        <Icon name="refresh" size={14} />
                        {t('chat.retryTurn')}
                      </button>
                    </div>
                  ) : null}
                </div>
              );
            case 'assistant':
              return (
                <div key={item.id} className="chat-msg chat-assistant" data-testid="chat-assistant">
                  {item.thinking ? (
                    <div className="chat-thinking">
                      <Collapsible title={item.streaming && !item.text ? t('chat.thinkingLive') : t('chat.thinking')} defaultOpen={false}>
                        <div className="chat-thinking-text">{item.thinking}</div>
                      </Collapsible>
                    </div>
                  ) : null}
                  {item.text ? <Markdown source={item.text} /> : item.streaming ? null : null}
                  {item.streaming ? <span className="chat-caret" aria-hidden="true" /> : null}
                  {!item.streaming && item.text ? (
                    <div className="chat-meta muted small">
                      {item.model ? <span className="mono">{item.model}</span> : null}
                      {item.stats ? (
                        <span title={t('chat.statsTitle')}>
                          {t('chat.statsLine', {
                            total: formatDuration(locale, item.stats.totalMs),
                            tokens: formatNumber(locale, item.stats.totalTokens),
                          })}
                        </span>
                      ) : null}
                      <CopyButton value={item.text} label={t('chat.copyReply')} />
                    </div>
                  ) : null}
                </div>
              );
            case 'tool':
              return <ToolCallCard key={item.id} item={item} />;
            case 'approval':
              return (
                <ApprovalCard
                  key={item.id}
                  item={item}
                  allowed={approvalsAllowed}
                  countdown={item.runId === ownRunId}
                  onDecide={(d) => handlers.onDecide(item, d)}
                />
              );
            case 'question':
              return <AskUserCard key={item.id} item={item} onAnswer={(a) => handlers.onAnswer(item, a)} />;
            case 'plan':
              return (
                <PlanCard
                  key={item.id}
                  item={item}
                  disabled={busy}
                  onAccept={() => handlers.onAcceptPlan(item)}
                  onRevise={() => handlers.onRevisePlan(item)}
                />
              );
            case 'tasks':
              return <TaskPlanCard key={item.id} item={item} />;
            case 'attachments':
              return (
                <div key={item.id} className="chat-notice muted small">
                  <Icon name="file" size={14} />
                  <span>
                    {t('chat.attachedFiles', { count: item.attached.length, files: item.attached.map((a) => a.path).join(', ') })}
                  </span>
                  {item.skipped.length ? (
                    <span>{t('chat.skippedFiles', { files: item.skipped.map((s) => s.path + (s.reason ? ' (' + s.reason + ')' : '')).join(', ') })}</span>
                  ) : null}
                </div>
              );
            case 'notice':
              return (
                <div key={item.id} className="chat-notice muted small">
                  <Icon name={item.tone === 'warning' ? 'alert' : 'info'} size={14} />
                  <span>{t(item.text.key, item.text.values ?? {})}</span>
                </div>
              );
            case 'raw':
              return (
                <div key={item.id} className="chat-msg chat-local">
                  <Markdown source={item.text} />
                </div>
              );
            case 'error': {
              // Known API codes are translated; agent failure codes (for example context_overflow) show the machine's text.
              const text = errorText(new ApiError(0, { code: item.code, message: item.message }));
              const translated = text.key === 'errors.generic' && item.message ? item.message : t(text.key, text.values);
              return (
                <Banner key={item.id} tone={item.retryable ? 'danger' : 'warning'} title={item.retryable ? t('chat.errorTitle') : t('chat.warningTitle')}>
                  <p>{translated === item.message || !item.message ? translated : translated + ' ' + item.message}</p>
                  {item === lastError && !busy && item.retryable ? (
                    <button type="button" className="btn btn-sm" onClick={handlers.onRetry}>
                      <Icon name="refresh" size={14} />
                      {t('common.retry')}
                    </button>
                  ) : null}
                </Banner>
              );
            }
            default:
              return null;
          }
        })}
      </div>
    </div>
  );
}

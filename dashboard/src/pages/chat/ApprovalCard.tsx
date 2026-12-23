import { useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Banner } from '../../components/Banner';
import { CodeBlock } from '../../components/CodeBlock';
import { Icon } from '../../components/Icon';
import type { ChatItem, Decision } from './chatModel';
import { parseArgs } from './chatModel';
import { toolText } from './ToolCallCard';

type ApprovalItem = Extract<ChatItem, { kind: 'approval' }>;
export type { Decision } from './chatModel';

/**
 * A tool waiting for approval. The page that owns the run counts down `toolAutoApproveSeconds` (paused while the tab
 * is hidden) and approves at zero, as the terminal does; the server keeps no timer of its own. When this machine
 * does not accept approvals through Mux Cloud, the request is still shown, with the reason, and cannot be answered.
 */
export function ApprovalCard({
  item,
  allowed,
  countdown,
  onDecide,
}: {
  item: ApprovalItem;
  /** False when relayed and `cloud.allowRemoteToolApproval` is off on the machine. */
  allowed: boolean;
  /** Whether this page runs the auto-approve countdown (only for its own run). */
  countdown: boolean;
  onDecide: (decision: Decision) => void;
}) {
  const { t } = useTranslation();
  const [remaining, setRemaining] = useState(item.seconds * 1000);
  const [busy, setBusy] = useState(false);
  const decided = useRef(false);
  const pending = item.status === 'pending';
  const timed = pending && allowed && countdown && item.seconds > 0;

  const decide = (decision: Decision) => {
    if (decided.current) return;
    decided.current = true;
    setBusy(true);
    onDecide(decision);
  };
  const decideRef = useRef(decide);
  decideRef.current = decide;

  useEffect(() => {
    if (!timed) return;
    let last = performance.now();
    const timer = setInterval(() => {
      const now = performance.now();
      const elapsed = now - last;
      last = now;
      if (document.hidden) return;
      setRemaining((value) => {
        const next = value - elapsed;
        if (next <= 0) decideRef.current('y');
        return Math.max(0, next);
      });
    }, 200);
    return () => clearInterval(timer);
  }, [timed]);

  const args = toolText(parseArgs(item.args));
  const outcome =
    item.status === 'y'
      ? t('chat.approvedOnce')
      : item.status === 'always'
        ? t('chat.approvedAlways')
        : item.status === 'always-tool'
          ? t('chat.approvedTool', { tool: item.toolName })
          : item.status === 'always-pattern'
            ? t('chat.approvedPattern', { pattern: item.suggestedPattern ?? '' })
        : item.status === 'n'
          ? t('chat.denied')
          : item.status === 'closed'
            ? t('chat.approvalClosed')
            : '';

  return (
    <div className={'chat-card chat-approval' + (pending ? ' pending' : '')} data-testid="chat-approval" role="group" aria-label={t('chat.approvalTitle', { tool: item.toolName })}>
      <div className="chat-card-head">
        <Icon name="shield" size={16} />
        <span className="cell-title">{t('chat.approvalTitle', { tool: item.toolName })}</span>
      </div>
      {args ? <CodeBlock text={args} /> : null}
      {item.matchedRule ? (
        <p className="muted small" data-testid="chat-approval-rule">
          {t('chat.askedByRule', { rule: item.matchedRule })}
        </p>
      ) : null}
      {pending && !allowed ? <Banner tone="warning">{t('chat.approvalRemoteOff')}</Banner> : null}
      {pending && allowed ? (
        <div className="chat-card-actions">
          <button type="button" className="btn btn-primary btn-sm" disabled={busy} onClick={() => decide('y')} data-testid="chat-approve">
            {t('chat.approve')}
          </button>
          <button type="button" className="btn btn-sm" disabled={busy} onClick={() => decide('always')}>
            {t('chat.approveAlways')}
          </button>
          <button type="button" className="btn btn-sm" disabled={busy} onClick={() => decide('always-tool')} data-testid="chat-approve-tool">
            {t('chat.approveTool', { tool: item.toolName })}
          </button>
          {item.suggestedPattern ? (
            <button type="button" className="btn btn-sm" disabled={busy} onClick={() => decide('always-pattern')} data-testid="chat-approve-pattern" title={item.suggestedPattern}>
              {t('chat.approvePattern', { pattern: item.suggestedPattern.length > 40 ? item.suggestedPattern.slice(0, 39) + '...' : item.suggestedPattern })}
            </button>
          ) : null}
          <button type="button" className="btn btn-sm btn-danger" disabled={busy} onClick={() => decide('n')} data-testid="chat-deny">
            {t('chat.deny')}
          </button>
          {timed ? (
            <span className="muted small" aria-live="polite">
              {t('chat.autoApproveIn', { seconds: Math.ceil(remaining / 1000) })}
            </span>
          ) : null}
        </div>
      ) : null}
      {outcome ? <p className="muted small">{outcome}</p> : null}
    </div>
  );
}

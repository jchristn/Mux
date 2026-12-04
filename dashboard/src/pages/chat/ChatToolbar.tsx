import { useId } from 'react';
import { useTranslation } from 'react-i18next';
import type { ChatCapabilities, EndpointDto } from '../../api';
import { Icon } from '../../components/Icon';

/**
 * The controls above the conversation: the endpoint, the folder a new conversation runs in, plan mode, auto-approve
 * (offered only when this caller may approve tools), context left, and New chat.
 */
export function ChatToolbar({
  endpoints,
  endpoint,
  onEndpoint,
  folder,
  onFolder,
  folderLocked,
  recentFolders,
  planMode,
  onPlanMode,
  autoApprove,
  onAutoApprove,
  capabilities,
  contextPercent,
  busy,
  mirrored,
  onNew,
  title,
}: {
  endpoints: EndpointDto[];
  endpoint: string;
  onEndpoint: (name: string) => void;
  folder: string;
  onFolder: (value: string) => void;
  folderLocked: boolean;
  recentFolders: string[];
  planMode: boolean;
  onPlanMode: (on: boolean) => void;
  autoApprove: boolean;
  onAutoApprove: (on: boolean) => void;
  capabilities: ChatCapabilities | null;
  contextPercent: number | null;
  busy: boolean;
  mirrored: boolean;
  onNew: () => void;
  title: string;
}) {
  const { t } = useTranslation();
  const ids = useId();
  const autoAllowed = capabilities?.autoApproveTools === true;
  const autoTip = autoAllowed
    ? t('chat.autoApproveHint')
    : capabilities?.reason === 'remote_approval_off'
      ? t('chat.autoApproveRemoteOff')
      : t('chat.autoApproveReadOnly');
  return (
    <div className="chat-toolbar">
      <div className="chat-toolbar-row">
        <h1 className="chat-title truncate" title={title}>
          {title}
        </h1>
        {mirrored ? (
          <span className="pill pill-info" title={t('chat.mirroredHint')}>
            <span className="dot" aria-hidden="true" />
            {t('chat.mirrored')}
          </span>
        ) : null}
        <span className="spacer" />
        {contextPercent !== null ? (
          <span className={'muted small' + (contextPercent < 15 ? ' text-warning' : '')} title={t('chat.contextHint')}>
            {t('chat.contextLeft', { percent: Math.round(contextPercent) })}
          </span>
        ) : null}
        <button type="button" className="btn btn-sm" onClick={onNew} disabled={busy} data-testid="chat-new">
          <Icon name="plus" size={16} />
          {t('chat.newChat')}
        </button>
      </div>
      <div className="chat-toolbar-row chat-controls">
        <label className="chat-control" htmlFor={ids + '-ep'}>
          <span className="muted small">{t('chat.endpoint')}</span>
          <select
            id={ids + '-ep'}
            className="select select-sm"
            value={endpoint}
            onChange={(e) => onEndpoint(e.target.value)}
            disabled={busy || !endpoints.length}
            data-testid="chat-endpoint"
          >
            {!endpoints.length ? <option value="">{t('chat.noEndpoints')}</option> : null}
            {endpoints.map((e) => (
              <option key={e.id ?? e.name} value={e.name}>
                {t('chat.endpointOption', { name: e.name, model: e.model })}
              </option>
            ))}
          </select>
        </label>
        <label className="chat-control chat-folder" htmlFor={ids + '-dir'}>
          <span className="muted small">{t('chat.folder')}</span>
          <input
            id={ids + '-dir'}
            className="input input-sm mono"
            value={folder}
            onChange={(e) => onFolder(e.target.value)}
            placeholder={t('chat.folderPlaceholder')}
            title={folderLocked ? t('chat.folderLocked') : t('chat.folderHint')}
            disabled={folderLocked || busy}
            list={ids + '-dirs'}
            spellCheck={false}
          />
          <datalist id={ids + '-dirs'}>
            {recentFolders.map((f) => (
              <option key={f} value={f} />
            ))}
          </datalist>
        </label>
        <label className="checkbox chat-toggle" title={t('chat.planModeHint')}>
          <input type="checkbox" checked={planMode} onChange={(e) => onPlanMode(e.target.checked)} disabled={busy} data-testid="chat-plan-mode" />
          <span>{t('chat.planMode')}</span>
        </label>
        <label className={'checkbox chat-toggle' + (autoAllowed ? '' : ' disabled')} title={autoTip}>
          <input
            type="checkbox"
            checked={autoAllowed && autoApprove}
            onChange={(e) => onAutoApprove(e.target.checked)}
            disabled={!autoAllowed || busy}
            aria-describedby={ids + '-auto'}
          />
          <span>{t('chat.autoApprove')}</span>
        </label>
        <span id={ids + '-auto'} className="sr-only">
          {autoTip}
        </span>
      </div>
      {autoAllowed && autoApprove ? <p className="chat-warning small">{t('chat.autoApproveOn')}</p> : null}
    </div>
  );
}

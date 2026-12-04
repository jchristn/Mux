import { useTranslation } from 'react-i18next';
import { StatePill } from '../../components/Badges';
import { Collapsible } from '../../components/Collapsible';
import { CodeBlock } from '../../components/CodeBlock';
import { Icon } from '../../components/Icon';
import { useLocale } from '../../i18n/runtime';
import { formatDuration } from '../../lib/format';
import type { ChatItem } from './chatModel';

type ToolItem = Extract<ChatItem, { kind: 'tool' }>;

/** Display text for tool arguments or results: strings as they are, anything else as indented JSON. */
export function toolText(value: unknown): string {
  if (value === undefined || value === null) return '';
  if (typeof value === 'string') return value;
  try {
    return JSON.stringify(value, null, 2);
  } catch {
    return String(value);
  }
}

/** A one-line summary of a tool's arguments: the first path, command, query, or pattern it names. */
export function toolSummary(args: unknown): string {
  if (!args || typeof args !== 'object') return typeof args === 'string' ? args.split('\n')[0].slice(0, 120) : '';
  const record = args as Record<string, unknown>;
  for (const key of ['path', 'file_path', 'command', 'query', 'pattern', 'url', 'name']) {
    const value = record[key];
    if (typeof value === 'string' && value) return value.split('\n')[0].slice(0, 120);
  }
  return '';
}

/** One tool call: its name, a summary of its arguments, its state, and the arguments and result on demand. */
export function ToolCallCard({ item }: { item: ToolItem }) {
  const { t } = useTranslation();
  const locale = useLocale();
  const tone = item.status === 'failed' ? 'danger' : item.status === 'succeeded' ? 'success' : 'info';
  const label =
    item.status === 'failed'
      ? t('chat.toolFailed')
      : item.status === 'succeeded'
        ? t('chat.toolSucceeded')
        : item.status === 'running'
          ? t('chat.toolRunning')
          : t('chat.toolProposed');
  const args = toolText(item.args);
  const result = toolText(item.result);
  const summary = toolSummary(item.args);
  return (
    <div className={'chat-tool chat-tool-' + item.status} data-testid="chat-tool">
      <div className="chat-tool-head">
        <Icon name="tool" size={16} />
        <span className="mono chat-tool-name">{item.name}</span>
        {summary ? (
          <span className="mono muted small truncate" title={summary}>
            {summary}
          </span>
        ) : null}
        <span className="spacer" />
        {item.elapsedMs ? <span className="muted small">{formatDuration(locale, item.elapsedMs)}</span> : null}
        <StatePill tone={tone} label={label} />
      </div>
      {args ? (
        <Collapsible title={t('chat.toolArguments')} copyValue={args} defaultOpen={false}>
          <CodeBlock text={args} />
        </Collapsible>
      ) : null}
      {result ? (
        <Collapsible title={t('chat.toolResult')} copyValue={result} defaultOpen={item.status === 'failed'}>
          <CodeBlock text={result} />
        </Collapsible>
      ) : null}
    </div>
  );
}

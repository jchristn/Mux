import { useMemo, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { MethodBadge } from '../../components/Badges';
import { useLocale } from '../../i18n/runtime';
import { formatRelativeTime } from '../../lib/format';
import { searchOperations, type OpenApiOperation } from '../../lib/openapi';

/** One request the explorer sent, kept in local storage so it can be picked again. */
export interface ExplorerHistoryItem {
  key: string;
  method: string;
  url: string;
  status: number;
  at: string;
}

/** The operation picker: search over method, path, summary, and operation id; tag groups; recent requests. */
export function ExplorerOperations({
  operations,
  selectedKey,
  history,
  onSelect,
  onClearHistory,
}: {
  operations: OpenApiOperation[];
  selectedKey: string;
  history: ExplorerHistoryItem[];
  onSelect: (key: string) => void;
  onClearHistory: () => void;
}) {
  const { t } = useTranslation();
  const locale = useLocale();
  const [term, setTerm] = useState('');
  const grouped = useMemo(() => {
    const map = new Map<string, OpenApiOperation[]>();
    for (const op of searchOperations(operations, term)) map.set(op.tag, [...(map.get(op.tag) ?? []), op]);
    return Array.from(map.entries());
  }, [operations, term]);
  const count = grouped.reduce((n, [, list]) => n + list.length, 0);

  return (
    <aside className="panel explorer-ops" aria-label={t('explorer.operations')}>
      <input
        className="input"
        type="search"
        value={term}
        onChange={(e) => setTerm(e.target.value)}
        placeholder={t('explorer.searchPlaceholder')}
        aria-label={t('explorer.search')}
      />
      <span className="small muted" role="status">
        {t('explorer.operationCount', { count })}
      </span>
      {history.length ? (
        <div className="explorer-recent">
          <div className="row explorer-recent-head">
            <span className="field-label">{t('explorer.history')}</span>
            <button type="button" className="btn btn-sm btn-ghost" onClick={onClearHistory}>
              {t('common.clear')}
            </button>
          </div>
          <div className="explorer-recent-list">
            {history.map((h, i) => (
              <button
                key={i}
                type="button"
                className="explorer-chip"
                onClick={() => onSelect(h.key)}
                title={t('explorer.historyItem', {
                  method: h.method,
                  url: h.url,
                  status: h.status,
                  time: formatRelativeTime(locale, h.at),
                })}
              >
                <MethodBadge method={h.method} />
                <span className="path">{h.url}</span>
                <span className="small muted">{h.status}</span>
              </button>
            ))}
          </div>
        </div>
      ) : null}
      <nav className="explorer-op-list" aria-label={t('explorer.operations')}>
        {grouped.length === 0 ? <p className="small muted">{t('explorer.noMatches')}</p> : null}
        {grouped.map(([tag, list]) => (
          <div key={tag} className="explorer-op-group">
            <h3 className="explorer-op-tag">{tag}</h3>
            {list.map((op) => (
              <button
                key={op.key}
                type="button"
                className={'explorer-op' + (op.key === selectedKey ? ' is-active' : '')}
                aria-current={op.key === selectedKey ? 'true' : undefined}
                onClick={() => onSelect(op.key)}
                title={op.summary || op.path}
              >
                <MethodBadge method={op.method} />
                <span className="explorer-op-text">
                  <span className="mono explorer-op-path">{op.path}</span>
                  {op.summary ? <span className="small muted explorer-op-summary">{op.summary}</span> : null}
                </span>
              </button>
            ))}
          </div>
        ))}
      </nav>
    </aside>
  );
}

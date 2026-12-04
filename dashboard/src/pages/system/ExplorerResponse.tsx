import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { RawResult } from './explorerRequest';
import { CodeBlock } from '../../components/CodeBlock';
import { ErrorBanner } from '../../components/ErrorBanner';
import { useLocale } from '../../i18n/runtime';
import { formatBytes, formatDuration } from '../../lib/format';
import { csharpSnippet, curlSnippet, fetchSnippet, type SnippetInput } from '../../lib/openapi';

type Tab = 'body' | 'headers' | 'code';

/** The response side of the explorer: status, timing, size, body, headers, streamed text, and generated code. */
export function ExplorerResponse({
  result,
  error,
  running,
  streamed,
  snippet,
  onRetry,
}: {
  result: RawResult | null;
  error: unknown;
  running: boolean;
  streamed: { text: string; bytes: number } | null;
  snippet: SnippetInput;
  onRetry: () => void;
}) {
  const { t } = useTranslation();
  const locale = useLocale();
  const [tab, setTab] = useState<Tab>('body');
  const shown: Tab = result ? tab : 'code';
  const tabs: Array<[Tab, string]> = [
    ['body', t('explorer.tabBody')],
    ['headers', t('explorer.tabHeaders')],
    ['code', t('explorer.tabCode')],
  ];

  return (
    <section className="panel form-stack" aria-labelledby="explorer-response-title" data-testid="explorer-response">
      <h2 id="explorer-response-title" className="section-title">
        {t('explorer.response')}
      </h2>
      {error ? <ErrorBanner error={error} onRetry={onRetry} /> : null}
      {running && streamed ? (
        <div className="form-stack" data-testid="explorer-stream">
          <span className="small muted" role="status">
            {t('explorer.receiving', { size: formatBytes(locale, streamed.bytes) })}
          </span>
          <pre className="code-block stream-log">{streamed.text}</pre>
        </div>
      ) : null}
      {!result && !error && !streamed ? <p className="small muted">{t('explorer.responseEmpty')}</p> : null}
      {result ? (
        <div className="row">
          <span className={'pill ' + (result.status < 400 ? 'pill-success' : 'pill-danger')}>{result.status}</span>
          <span className="small muted">
            {t('explorer.statusLine', {
              status: result.status,
              text: result.statusText,
              duration: formatDuration(locale, result.durationMs),
              size: formatBytes(locale, result.bytes),
            })}
          </span>
        </div>
      ) : null}
      {result ? (
        <div className="tabs" role="tablist">
          {tabs.map(([id, label]) => (
            <button key={id} type="button" role="tab" aria-selected={shown === id} onClick={() => setTab(id)}>
              {label}
            </button>
          ))}
        </div>
      ) : null}
      {result && shown === 'body' ? <CodeBlock text={result.bodyText} pretty label={t('explorer.tabBody')} /> : null}
      {result && shown === 'headers' ? (
        <CodeBlock text={JSON.stringify(result.headers, null, 2)} label={t('explorer.tabHeaders')} />
      ) : null}
      {shown === 'code' ? (
        <div className="form-stack">
          <p className="small muted">{t('explorer.snippetNote')}</p>
          <span className="field-label">{t('explorer.curl')}</span>
          <CodeBlock text={curlSnippet(snippet)} label={t('explorer.curl')} />
          <span className="field-label">{t('explorer.fetch')}</span>
          <CodeBlock text={fetchSnippet(snippet)} label={t('explorer.fetch')} />
          <span className="field-label">{t('explorer.csharp')}</span>
          <CodeBlock text={csharpSnippet(snippet)} label={t('explorer.csharp')} />
        </div>
      ) : null}
    </section>
  );
}

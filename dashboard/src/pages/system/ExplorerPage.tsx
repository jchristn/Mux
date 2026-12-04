import { useCallback, useEffect, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { mux } from '../../api';
import { MethodBadge } from '../../components/Badges';
import { ConfirmModal } from '../../components/ConfirmModal';
import { CopyButton } from '../../components/CopyButton';
import { EmptyState } from '../../components/DataTable';
import { ErrorBanner } from '../../components/ErrorBanner';
import { Icon } from '../../components/Icon';
import { PageHeader } from '../../components/PageHeader';
import { Loading } from '../../components/Spinner';
import { useAuth } from '../../context/AuthContext';
import { usePageTitle } from '../../context/PageTitleContext';
import { usePersistentState } from '../../hooks/usePersistentState';
import { relayBase } from '../../lib/basePath';
import { flattenOpenApi, resolvePath, type OpenApiOperation } from '../../lib/openapi';
import { ExplorerOperations, type ExplorerHistoryItem } from './ExplorerOperations';
import { ExplorerResponse } from './ExplorerResponse';
import { snippetBase, snippetHeaders } from './explorerModel';
import { runRaw, type RawResult } from './explorerRequest';

/**
 * API Explorer: every route of this server from its live `/openapi.json`, run with the page's own session (no key
 * entry). Shows the response with timing and size, and generates curl, fetch, and C# snippets that call the machine
 * at 127.0.0.1 with an API key placeholder.
 */
export function ExplorerPage() {
  const { t } = useTranslation();
  const { relayed } = useAuth();
  usePageTitle(t('explorer.title'));
  const [ops, setOps] = useState<OpenApiOperation[] | null>(null);
  const [specError, setSpecError] = useState<unknown>(null);
  const [selectedKey, setSelectedKey] = usePersistentState<string>('mux.dashboard.explorer.selected', '');
  const [history, setHistory] = usePersistentState<ExplorerHistoryItem[]>('mux.dashboard.explorer.history', []);
  const [values, setValues] = useState<Record<string, string>>({});
  const [headers, setHeaders] = useState<Array<{ name: string; value: string }>>([]);
  const [body, setBody] = useState('');
  const [bodyError, setBodyError] = useState('');
  const [result, setResult] = useState<RawResult | null>(null);
  const [runError, setRunError] = useState<unknown>(null);
  const [running, setRunning] = useState(false);
  const [confirm, setConfirm] = useState(false);
  const [streamed, setStreamed] = useState<{ text: string; bytes: number } | null>(null);
  const [listener, setListener] = useState<{ port: number | null; ssl: boolean }>({ port: null, ssl: false });
  const abort = useRef<AbortController | null>(null);

  const loadSpec = useCallback(() => {
    setSpecError(null);
    mux
      .openApiDocument()
      .then((doc) => setOps(flattenOpenApi(doc, t('explorer.untagged'))))
      .catch((e: unknown) => setSpecError(e));
  }, [t]);

  useEffect(() => {
    loadSpec();
  }, [loadSpec]);

  // Snippets from a relayed page target the machine's own listener, so they need its port.
  useEffect(() => {
    if (!relayed) return;
    mux.settings
      .getSettingsFields()
      .then((r) => {
        const port = r.fields.find((f) => f.path === 'rest.port')?.value;
        const ssl = r.fields.find((f) => f.path === 'rest.ssl')?.value === true;
        setListener({ port: typeof port === 'number' ? port : null, ssl });
      })
      .catch(() => undefined);
  }, [relayed]);

  const selected = ops?.find((o) => o.key === selectedKey) ?? null;
  useEffect(() => {
    setValues({});
    setHeaders([]);
    setBody(selected?.bodyExample ?? '');
    setBodyError('');
    setResult(null);
    setRunError(null);
  }, [selectedKey, selected?.bodyExample]);

  const path = selected ? resolvePath(selected, values) : '';
  const url = window.location.origin + relayBase() + path;
  const headerMap = Object.fromEntries(headers.filter((h) => h.name.trim()).map((h) => [h.name.trim(), h.value]));
  const sendsBody = !!selected && selected.hasBody && body.trim().length > 0;
  const missing = selected
    ? selected.parameters.filter((p) => p.in === 'path' && !values['path:' + p.name]).map((p) => p.name)
    : [];
  const snippet = {
    method: selected?.method ?? 'GET',
    url: snippetBase(window.location.origin, relayed, listener.port, listener.ssl) + path,
    headers: snippetHeaders(headerMap, sendsBody),
    body: sendsBody ? body : null,
  };

  const run = async () => {
    if (!selected) return;
    if (sendsBody) {
      try {
        JSON.parse(body);
      } catch (e) {
        setBodyError(t('explorer.invalidJson', { message: (e as Error).message }));
        return;
      }
    }
    setBodyError('');
    setRunning(true);
    setRunError(null);
    setResult(null);
    setStreamed(null);
    abort.current = new AbortController();
    try {
      const r = await runRaw(
        selected.method,
        path,
        sendsBody ? body : null,
        headerMap,
        abort.current.signal,
        (text, bytes) => setStreamed({ text, bytes }),
      );
      setResult(r);
      setHistory(
        [
          { key: selected.key, method: selected.method, url: path, status: r.status, at: new Date().toISOString() },
          ...history,
        ].slice(0, 12),
      );
    } catch (e) {
      setRunError(e);
    } finally {
      setRunning(false);
      setStreamed(null);
      abort.current = null;
    }
  };

  if (specError) {
    return (
      <div className="page">
        <PageHeader title={t('explorer.title')} subtitle={t('explorer.subtitle')} />
        <ErrorBanner error={specError} title={t('explorer.noSpec')} onRetry={loadSpec} />
      </div>
    );
  }
  if (!ops) return <Loading />;

  return (
    <div className="page page-wide">
      <PageHeader title={t('explorer.title')} subtitle={t('explorer.subtitle')} />
      <div className="explorer-layout">
        <ExplorerOperations
          operations={ops}
          selectedKey={selected ? selectedKey : ''}
          history={history}
          onSelect={setSelectedKey}
          onClearHistory={() => setHistory([])}
        />
        <div className="form-stack explorer-main">
          {!selected ? (
            <div className="panel" data-testid="explorer-empty">
              <EmptyState
                icon="terminal"
                title={t('explorer.pickTitle')}
                body={t('explorer.pickBody', { count: ops.length })}
              />
            </div>
          ) : (
            <section
              className="panel form-stack"
              aria-labelledby="explorer-request-title"
              data-testid="explorer-request"
            >
              <h2 id="explorer-request-title" className="sr-only">
                {t('explorer.request')}
              </h2>
              <div className="row explorer-op-head">
                <MethodBadge method={selected.method} />
                <strong className="mono explorer-op-title">{selected.path}</strong>
                {selected.operationId ? <span className="muted small mono">{selected.operationId}</span> : null}
              </div>
              {selected.summary ? <p className="small muted">{selected.summary}</p> : null}
              {selected.bodySchema || selected.responseSchema ? (
                <p className="small muted" data-testid="explorer-schemas">
                  {selected.bodySchema ? t('explorer.bodySchema', { name: selected.bodySchema }) : null}
                  {selected.bodySchema && selected.responseSchema ? ' ' : null}
                  {selected.responseSchema ? t('explorer.responseSchema', { name: selected.responseSchema }) : null}
                </p>
              ) : null}
              {(['path', 'query'] as const).map((where) => {
                const list = selected.parameters.filter((p) => p.in === where);
                if (!list.length) return null;
                return (
                  <fieldset key={where} className="plain-fieldset form-stack">
                    <legend className="field-label">
                      {where === 'path' ? t('explorer.pathParams') : t('explorer.queryParams')}
                    </legend>
                    <div className="form-grid form-grid-2">
                      {list.map((p) => {
                        const id = 'p-' + where + '-' + p.name;
                        const value = values[where + ':' + p.name] ?? '';
                        const set = (v: string) => setValues({ ...values, [where + ':' + p.name]: v });
                        return (
                          <div className="field" key={p.name}>
                            <label htmlFor={id}>
                              <span className="mono">{p.name}</span>{' '}
                              {p.required ? <span className="pill pill-warning">{t('common.required')}</span> : null}
                            </label>
                            {p.values.length ? (
                              <select
                                id={id}
                                className="select mono"
                                value={value}
                                onChange={(e) => set(e.target.value)}
                              >
                                <option value="">{t('explorer.notSet')}</option>
                                {p.values.map((v) => (
                                  <option key={v} value={v}>
                                    {v}
                                  </option>
                                ))}
                              </select>
                            ) : (
                              <input
                                id={id}
                                className="input mono"
                                placeholder={p.format || p.type}
                                value={value}
                                onChange={(e) => set(e.target.value)}
                              />
                            )}
                            {p.description ? <span className="field-hint">{p.description}</span> : null}
                          </div>
                        );
                      })}
                    </div>
                  </fieldset>
                );
              })}
              <fieldset className="plain-fieldset form-stack">
                <legend className="field-label">{t('explorer.headers')}</legend>
                <p className="field-hint">{t('explorer.headersHint')}</p>
                {headers.map((h, i) => (
                  <div className="header-row" key={i}>
                    <input
                      className="input mono"
                      placeholder={t('explorer.headerName')}
                      aria-label={t('explorer.headerName')}
                      value={h.name}
                      onChange={(e) =>
                        setHeaders(headers.map((x, j) => (j === i ? { ...x, name: e.target.value } : x)))
                      }
                    />
                    <input
                      className="input mono"
                      placeholder={t('explorer.headerValue')}
                      aria-label={t('explorer.headerValue')}
                      value={h.value}
                      onChange={(e) =>
                        setHeaders(headers.map((x, j) => (j === i ? { ...x, value: e.target.value } : x)))
                      }
                    />
                    <button
                      type="button"
                      className="icon-btn"
                      onClick={() => setHeaders(headers.filter((_, j) => j !== i))}
                      aria-label={t('common.delete')}
                      title={t('common.delete')}
                    >
                      <Icon name="trash" />
                    </button>
                  </div>
                ))}
                <div>
                  <button
                    type="button"
                    className="btn btn-sm"
                    onClick={() => setHeaders([...headers, { name: '', value: '' }])}
                  >
                    <Icon name="plus" size={14} />
                    {t('explorer.addHeader')}
                  </button>
                </div>
              </fieldset>
              {selected.hasBody ? (
                <div className="field">
                  <div className="row explorer-body-head">
                    <label htmlFor="explorer-body" className="field-label">
                      {t('explorer.body')}
                    </label>
                    <span className="row">
                      <CopyButton value={body} label={t('explorer.body')} />
                      <button
                        type="button"
                        className="btn btn-sm btn-ghost"
                        onClick={() => {
                          try {
                            setBody(JSON.stringify(JSON.parse(body), null, 2));
                            setBodyError('');
                          } catch (e) {
                            setBodyError(t('explorer.invalidJson', { message: (e as Error).message }));
                          }
                        }}
                      >
                        {t('explorer.formatBody')}
                      </button>
                    </span>
                  </div>
                  <textarea
                    id="explorer-body"
                    className="textarea mono explorer-body"
                    value={body}
                    onChange={(e) => setBody(e.target.value)}
                    aria-invalid={!!bodyError}
                    spellCheck={false}
                    rows={10}
                  />
                  {bodyError ? <span className="field-error">{bodyError}</span> : null}
                </div>
              ) : null}
              <div className="field">
                <span className="field-label">{t('explorer.resolvedUrl')}</span>
                <span className="copyable">
                  <code className="value">{url}</code>
                  <CopyButton value={url} label={t('explorer.resolvedUrl')} />
                </span>
              </div>
              {missing.length ? (
                <span className="field-error">{t('explorer.missingPath', { names: missing.join(', ') })}</span>
              ) : null}
              <div className="form-actions">
                {running ? (
                  <button type="button" className="btn" onClick={() => abort.current?.abort()}>
                    <Icon name="stop" size={14} />
                    {t('explorer.stop')}
                  </button>
                ) : null}
                <button
                  type="button"
                  className="btn btn-primary"
                  disabled={running || missing.length > 0}
                  onClick={() => (selected.destructive ? setConfirm(true) : void run())}
                  data-testid="explorer-send"
                >
                  <Icon name="send" size={14} />
                  {running ? t('explorer.executing') : t('explorer.execute')}
                </button>
              </div>
            </section>
          )}
          {selected ? (
            <ExplorerResponse
              result={result}
              error={runError}
              running={running}
              streamed={streamed}
              snippet={snippet}
              onRetry={() => void run()}
            />
          ) : null}
        </div>
      </div>
      {confirm && selected ? (
        <ConfirmModal
          title={t('explorer.confirmTitle', { method: selected.method, path })}
          body={t('explorer.confirmBody')}
          confirmLabel={t('explorer.execute')}
          danger
          onClose={() => setConfirm(false)}
          onConfirm={() => {
            void run();
          }}
        />
      ) : null}
    </div>
  );
}

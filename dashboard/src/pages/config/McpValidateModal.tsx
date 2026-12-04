import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { mux, type McpServerDto, type McpValidateResponseDto } from '../../api';
import { StatePill } from '../../components/Badges';
import { CodeBlock } from '../../components/CodeBlock';
import { CopyButton } from '../../components/CopyButton';
import { ErrorBanner } from '../../components/ErrorBanner';
import { Modal } from '../../components/Modal';
import { Loading } from '../../components/Spinner';
import { useLocale } from '../../i18n/runtime';
import { formatDuration } from '../../lib/format';

/**
 * Connect to an MCP server and show the outcome: the tools it offers, or the one-line cause followed by the server's
 * diagnosis (URL, HTTP status, headers, body, client error, or a stdio server's stderr). A saved server is validated
 * by id; an unsaved form by its body (the stored secret of a server with the same name is used when none is typed).
 */
export function McpValidateModal({
  saved,
  unsaved,
  onClose,
}: {
  saved?: McpServerDto;
  unsaved?: Partial<McpServerDto>;
  onClose: () => void;
}) {
  const { t } = useTranslation();
  const locale = useLocale();
  const [result, setResult] = useState<McpValidateResponseDto | null>(null);
  const [error, setError] = useState<unknown>(null);
  const [attempt, setAttempt] = useState(0);
  const name = saved?.name ?? unsaved?.name ?? '';

  useEffect(() => {
    let live = true;
    setResult(null);
    setError(null);
    const call = saved?.id ? mux.mcpServers.validateSavedMcpServer(saved.id, {}) : mux.mcpServers.validateMcpServer({ server: unsaved ?? {}, timeoutSeconds: 20 });
    call.then(
      (r) => live && setResult(r),
      (e) => live && setError(e),
    );
    return () => {
      live = false;
    };
  }, [saved, unsaved, attempt]);

  const report = result
    ? result.connected
      ? result.tools.join('\n')
      : [result.error ?? '', result.details ?? ''].filter(Boolean).join('\n')
    : '';

  return (
    <Modal
      title={t('mcp.validateTitle', { name })}
      size="lg"
      onClose={onClose}
      footer={
        <>
          {report ? <CopyButton value={report} label={t('mcp.detailsLabel')} /> : null}
          <button type="button" className="btn" onClick={() => setAttempt((n) => n + 1)} disabled={!result && !error}>
            {t('common.retry')}
          </button>
          <button type="button" className="btn btn-primary" onClick={onClose} data-autofocus>
            {t('common.close')}
          </button>
        </>
      }
    >
      <div className="form-stack" data-testid="mcp-validate">
        {!result && !error ? (
          <>
            <Loading />
            <p className="muted small">{t('mcp.connecting', { name })}</p>
          </>
        ) : null}
        {error ? <ErrorBanner error={error} /> : null}
        {result ? (
          <>
            <div className="config-inline">
              <StatePill
                tone={result.connected ? 'success' : 'danger'}
                label={result.connected ? t('mcp.connected') : t('mcp.failed')}
              />
              <span className="muted small mono">{result.method}</span>
              <span className="muted small">{formatDuration(locale, result.elapsedMs)}</span>
            </div>
            {result.connected ? (
              <>
                <h3 className="section-title">{t('mcp.tools', { count: result.toolCount })}</h3>
                {result.tools.length ? (
                  <ul className="config-tool-list">
                    {result.tools.map((tool) => (
                      <li key={tool} className="chip mono">
                        {tool}
                      </li>
                    ))}
                  </ul>
                ) : (
                  <p className="muted">{t('mcp.noTools')}</p>
                )}
              </>
            ) : (
              <>
                <p className="config-error">{result.error}</p>
                {result.details ? <CodeBlock text={result.details} /> : null}
              </>
            )}
          </>
        ) : null}
      </div>
    </Modal>
  );
}

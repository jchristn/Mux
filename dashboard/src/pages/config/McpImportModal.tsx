import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { mux, type McpImportCandidateDto, type McpImportCandidatesResponseDto } from '../../api';
import { StatePill } from '../../components/Badges';
import { ErrorBanner } from '../../components/ErrorBanner';
import { TextField } from '../../components/Fields';
import { Modal } from '../../components/Modal';
import { Loading } from '../../components/Spinner';
import { useToast } from '../../context/ToastContext';
import {
  REASON_KEY,
  buildRequest,
  candidateDetail,
  defaultSelection,
  groupCandidates,
  referencedVariables,
  type McpImportSelection,
} from './mcpImportModel';

/**
 * Import MCP servers from other tools on the machine (parity with `mux mcp import`, the TUI's `/mcp` Import, and the
 * desktop app): lists every file Claude Desktop, Claude Code, Cursor, VS Code, Codex, and Gemini CLI keep servers in,
 * with a box on each new server (checked for the user's own files, unchecked for project files) and the reason on each
 * skipped one. Literal secrets are never sent to the page; a second box per server copies them on import.
 */
export function McpImportModal({ onClose, onImported }: { onClose: () => void; onImported: () => void }) {
  const { t } = useTranslation();
  const toast = useToast();
  const [projectDirectory, setProjectDirectory] = useState('');
  const [scanned, setScanned] = useState('');
  const [scan, setScan] = useState<McpImportCandidatesResponseDto | null>(null);
  const [selection, setSelection] = useState<McpImportSelection>({ selected: new Set(), secrets: new Set() });
  const [error, setError] = useState<unknown>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    let live = true;
    setScan(null);
    setError(null);
    mux.mcpServers.listMcpImportCandidates(scanned ? { projectDirectory: scanned } : undefined).then(
      (r) => {
        if (!live) return;
        setScan(r);
        setSelection(defaultSelection(groupCandidates(r)));
      },
      (e) => live && setError(e),
    );
    return () => {
      live = false;
    };
  }, [scanned]);

  const groups = scan ? groupCandidates(scan) : [];
  const toggle = (key: 'selected' | 'secrets', id: string, on: boolean) =>
    setSelection((prev) => {
      const next = new Set(prev[key]);
      if (on) next.add(id);
      else next.delete(id);
      return { ...prev, [key]: next };
    });

  const runImport = async () => {
    setBusy(true);
    setError(null);
    try {
      const result = await mux.mcpServers.importMcpServers(buildRequest(selection, scanned));
      toast.success(t('mcpImport.done', { imported: result.imported.length, skipped: result.skipped.length }));
      const vars = referencedVariables(result.imported, selection.secrets);
      if (vars.length > 0) toast.success(t('mcpImport.setEnv', { names: vars.join(', ') }));
      if (result.imported.length > 0) onImported();
      onClose();
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  };

  const reason = (c: McpImportCandidateDto) =>
    c.reasonCode && REASON_KEY[c.reasonCode] ? t(REASON_KEY[c.reasonCode]) : (c.reason ?? '');

  return (
    <Modal
      title={t('mcpImport.title')}
      subtitle={t('mcpImport.intro')}
      size="lg"
      onClose={onClose}
      footer={
        <>
          <button type="button" className="btn" onClick={onClose}>
            {t('common.cancel')}
          </button>
          <button
            type="button"
            className="btn btn-primary"
            onClick={() => void runImport()}
            disabled={busy || selection.selected.size === 0}
          >
            {t('mcpImport.import')}
          </button>
        </>
      }
    >
      <div className="form-stack" data-testid="mcp-import">
        <div className="form-stack">
          <TextField
            id="mcp-import-project"
            label={t('mcpImport.projectDirectory')}
            hint={t('mcpImport.projectDirectoryHint')}
            value={projectDirectory}
            onChange={setProjectDirectory}
            mono
          />
          <button
            type="button"
            className="btn"
            onClick={() => setScanned(projectDirectory.trim())}
            disabled={!scan && !error}
          >
            {t('mcpImport.scan')}
          </button>
        </div>
        {error ? <ErrorBanner error={error} /> : null}
        {!scan && !error ? (
          <>
            <Loading />
            <p className="muted small">{t('mcpImport.scanning')}</p>
          </>
        ) : null}
        {scan && groups.length === 0 ? <p className="muted">{t('mcpImport.none')}</p> : null}
        {scan && groups.length > 0 && !scan.candidates.some((c) => c.importable) ? (
          <p className="muted">{t('mcpImport.nothingNew')}</p>
        ) : null}
        {groups.map((g) => (
          <section
            key={g.report.sourceKey + g.report.path}
            className="form-stack"
            data-testid={'mcp-import-group-' + g.report.sourceKey}
          >
            <div>
              <strong>
                {g.report.scope === 'project'
                  ? t('mcpImport.projectFile', { source: g.report.sourceName })
                  : g.report.sourceName}
              </strong>
              <div className="muted small mono">{g.report.path}</div>
              {g.report.error ? (
                <div className="field-error">{t('mcpImport.unreadable', { error: g.report.error })}</div>
              ) : null}
            </div>
            {g.candidates.map((c) => (
              <div key={c.id} className="field" data-testid={'mcp-import-candidate-' + c.id}>
                <label className="checkbox" htmlFor={'mcp-import-' + c.id}>
                  <input
                    id={'mcp-import-' + c.id}
                    type="checkbox"
                    checked={selection.selected.has(c.id)}
                    disabled={!c.importable || busy}
                    onChange={(e) => toggle('selected', c.id, e.target.checked)}
                  />
                  <span>
                    {c.name} <span className="muted small mono">{candidateDetail(c)}</span>
                  </span>
                  {c.importable ? null : <StatePill tone="neutral" label={t('mcpImport.skipped')} />}
                </label>
                {c.importable ? null : <span className="field-hint">{reason(c)}</span>}
                {c.importable && c.secrets.length > 0 ? (
                  <label className="checkbox field-hint" htmlFor={'mcp-import-secrets-' + c.id}>
                    <input
                      id={'mcp-import-secrets-' + c.id}
                      type="checkbox"
                      checked={selection.secrets.has(c.id)}
                      disabled={busy || !selection.selected.has(c.id)}
                      onChange={(e) => toggle('secrets', c.id, e.target.checked)}
                    />
                    <span>{t('mcpImport.copySecrets', { keys: c.secrets.map((s) => s.key).join(', ') })}</span>
                  </label>
                ) : null}
                {c.warnings.map((w) => (
                  <span key={w} className="field-hint">
                    {w}
                  </span>
                ))}
              </div>
            ))}
          </section>
        ))}
      </div>
    </Modal>
  );
}

import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { mux, type McpServerDto } from '../../api';
import { StatePill } from '../../components/Badges';
import { CopyableId } from '../../components/CopyButton';
import type { Column } from '../../components/DataTable';
import { FieldSection, SecretField, SelectField, TextAreaField, TextField } from '../../components/Fields';
import { useServerFieldErrors } from '../../components/FormField';
import { FormModal } from '../../components/FormModal';
import { Icon } from '../../components/Icon';
import { useToast } from '../../context/ToastContext';
import {
  MCP_AUTH_TYPES,
  MCP_TRANSPORTS,
  blankMcp,
  copyName,
  joinArgs,
  mcpBody,
  mcpTarget,
  mcpToForm,
  validateMcp,
  type McpForm,
} from './configModel';
import { McpImportModal } from './McpImportModal';
import { McpValidateModal } from './McpValidateModal';
import { RecordPage } from './RecordPage';

/** Catalog keys of the transport and authentication labels (listed so the i18n gate sees every key in use). */
const TRANSPORT_LABEL: Record<string, string> = { stdio: 'mcp.transport_stdio', http: 'mcp.transport_http' };
const AUTH_LABEL: Record<string, string> = {
  none: 'mcp.auth_none',
  bearer: 'mcp.auth_bearer',
  apikey: 'mcp.auth_apikey',
};
const authLabel = (type: string) => AUTH_LABEL[type] ?? AUTH_LABEL.none;

/** MCP tool servers (`mcp-servers.json`): stdio processes or HTTP servers that give the agent extra tools. */
export function McpPage() {
  const { t } = useTranslation();
  const [validating, setValidating] = useState<McpServerDto | null>(null);
  const [importing, setImporting] = useState(false);
  const [reloadKey, setReloadKey] = useState(0);
  const columns: Column<McpServerDto>[] = [
    {
      id: 'name',
      header: t('mcp.colName'),
      pinned: true,
      sortKey: 'name',
      mobile: 'title',
      render: (s) => <span className="cell-title">{s.name}</span>,
    },
    {
      id: 'transport',
      header: t('mcp.colTransport'),
      sortKey: 'transport',
      mobile: 'badge',
      render: (s) => <StatePill tone="neutral" label={s.transport} />,
    },
    {
      id: 'target',
      header: t('mcp.colTarget'),
      className: 'mono',
      mobile: 'meta',
      render: (s) => <span className="truncate">{mcpTarget(s)}</span>,
    },
    {
      id: 'auth',
      header: t('mcp.colAuth'),
      hideBelow: 'lg',
      render: (s) =>
        s.transport === 'http' && s.authType !== 'none' ? (
          <StatePill tone={s.authSecretSet ? 'success' : 'warning'} label={t(authLabel(s.authType))} />
        ) : (
          <span className="muted small">{t(AUTH_LABEL.none)}</span>
        ),
    },
    {
      id: 'id',
      header: t('common.id'),
      defaultHidden: true,
      render: (s) => (s.id ? <CopyableId value={s.id} /> : null),
    },
  ];

  return (
    <>
      <RecordPage<McpServerDto>
        key={reloadKey}
        tableId="mcp"
        title={t('mcp.title')}
        subtitle={t('mcp.subtitle')}
        liveSection="mcpServers"
        actions={
          <button
            type="button"
            className="btn"
            onClick={() => setImporting(true)}
            title={t('mcpImport.openHint')}
            data-testid="mcp-import-open"
          >
            <Icon name="download" size={16} />
            {t('mcpImport.open')}
          </button>
        }
        columns={columns}
        fetchPage={(q) => mux.mcpServers.listMcpServers(q)}
        remove={(id) => mux.mcpServers.deleteMcpServer(id)}
        addLabel={t('mcp.add')}
        emptyIcon="puzzle"
        emptyTitle={t('mcp.empty')}
        emptyBody={t('mcp.emptyBody')}
        deleteTitle={(s) => t('mcp.deleteTitle', { name: s.name })}
        deleteBody={() => t('mcp.deleteBody')}
        extraActions={(s) => [{ label: t('mcp.validate'), icon: 'activity', onSelect: () => setValidating(s) }]}
        detail={(s) => [
          {
            title: t('mcp.sectionConnection'),
            rows: [
              { label: t('mcp.transport'), value: s.transport, mono: true },
              ...(s.transport === 'http'
                ? [
                    { label: t('mcp.url'), value: s.url, mono: true },
                    { label: t('mcp.mcpPath'), value: s.mcpPath, mono: true },
                    { label: t('mcp.authType'), value: t(authLabel(s.authType)) },
                    ...(s.authType === 'apikey'
                      ? [{ label: t('mcp.authHeader'), value: s.authHeader, mono: true }]
                      : []),
                    ...(s.authType !== 'none'
                      ? [{ label: t('mcp.authSecret'), value: s.authSecretSet ? t('common.set') : t('common.notSet') }]
                      : []),
                  ]
                : [
                    { label: t('mcp.command'), value: s.command, mono: true },
                    { label: t('mcp.args'), value: joinArgs(s.args), mono: true, block: true },
                    { label: t('mcp.env'), value: (s.env ?? []).map((e) => e.split('=')[0]).join(', '), mono: true },
                  ]),
            ],
          },
        ]}
        form={(p) => <McpFormModal {...p} />}
      />
      {validating ? <McpValidateModal saved={validating} onClose={() => setValidating(null)} /> : null}
      {importing ? (
        <McpImportModal onClose={() => setImporting(false)} onImported={() => setReloadKey((n) => n + 1)} />
      ) : null}
    </>
  );
}

function McpFormModal({
  mode,
  source,
  rows,
  onClose,
  onSaved,
}: {
  mode: 'create' | 'edit';
  source: McpServerDto | null;
  rows: McpServerDto[];
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useTranslation();
  const toast = useToast();
  const [form, setForm] = useState<McpForm>(() => {
    if (!source) return blankMcp();
    const copy = mcpToForm(source);
    return mode === 'edit'
      ? copy
      : {
          ...copy,
          name: copyName(
            source.name,
            rows.map((r) => r.name),
          ),
        };
  });
  const [touched, setTouched] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const [testing, setTesting] = useState<Partial<McpServerDto> | null>(null);
  const server = useServerFieldErrors(error);
  const local = touched ? validateMcp(form) : {};
  const err = (field: string) => (local[field] ? t(local[field]) : server(field));
  const set = <K extends keyof McpForm>(key: K, value: McpForm[K]) => setForm((f) => ({ ...f, [key]: value }));
  const http = form.transport === 'http';
  const secretStored = mode === 'edit' && !!source?.authSecretSet;

  const submit = async () => {
    setTouched(true);
    if (Object.keys(validateMcp(form)).length) return;
    setBusy(true);
    setError(null);
    try {
      const body = mcpBody(form);
      const saved =
        mode === 'edit' && source?.id
          ? await mux.mcpServers.replaceMcpServer(source.id, body)
          : await mux.mcpServers.createMcpServer(body);
      toast.success(mode === 'edit' ? t('mcp.saved', { name: saved.name }) : t('mcp.created', { name: saved.name }));
      onSaved();
    } catch (e) {
      setError(e);
      setBusy(false);
    }
  };

  const test = () => {
    setTouched(true);
    if (Object.keys(validateMcp(form)).length) return;
    setTesting(mcpBody(form));
  };

  return (
    <>
      <FormModal
        id="mcp-form"
        title={
          mode === 'edit'
            ? t('mcp.editTitle', { name: source?.name })
            : source
              ? t('mcp.duplicateTitle', { name: source.name })
              : t('mcp.createTitle')
        }
        subtitle={t('mcp.formSubtitle')}
        size="lg"
        busy={busy}
        error={error}
        onSubmit={submit}
        onClose={onClose}
        extraFooter={
          <button type="button" className="btn" onClick={test} data-testid="mcp-test">
            <Icon name="activity" size={16} />
            {t('mcp.test')}
          </button>
        }
      >
        <FieldSection title={t('mcp.sectionServer')}>
          <TextField
            id="mcp-name"
            label={t('mcp.name')}
            hint={mode === 'edit' ? t('mcp.nameFixed') : t('mcp.nameHint')}
            error={err('name')}
            value={form.name}
            onChange={(v) => set('name', v)}
            disabled={mode === 'edit'}
            autoFocus={mode !== 'edit'}
          />
          <SelectField
            id="mcp-transport"
            label={t('mcp.transport')}
            hint={t('mcp.transportHint')}
            value={form.transport}
            onChange={(v) => set('transport', v)}
            options={MCP_TRANSPORTS.map((v) => [v, t(TRANSPORT_LABEL[v])])}
          />
        </FieldSection>
        {http ? (
          <FieldSection title={t('mcp.sectionHttp')}>
            <TextField
              id="mcp-url"
              label={t('mcp.url')}
              hint={t('mcp.urlHint')}
              error={err('url')}
              value={form.url}
              onChange={(v) => set('url', v)}
              placeholder="http://127.0.0.1:3000"
              mono
            />
            <TextField
              id="mcp-path"
              label={t('mcp.mcpPath')}
              hint={t('mcp.mcpPathHint')}
              error={err('mcpPath')}
              value={form.mcpPath}
              onChange={(v) => set('mcpPath', v)}
              placeholder="/mcp"
              mono
            />
            <SelectField
              id="mcp-auth"
              label={t('mcp.authType')}
              hint={t('mcp.authTypeHint')}
              value={form.authType}
              onChange={(v) => set('authType', v)}
              options={MCP_AUTH_TYPES.map((v) => [v, t(authLabel(v))])}
            />
            {form.authType === 'apikey' ? (
              <TextField
                id="mcp-auth-header"
                label={t('mcp.authHeader')}
                hint={t('mcp.authHeaderHint')}
                error={err('authHeader')}
                value={form.authHeader}
                onChange={(v) => set('authHeader', v)}
                mono
              />
            ) : null}
            {form.authType !== 'none' ? (
              <SecretField
                id="mcp-secret"
                label={t('mcp.authSecret')}
                hint={
                  secretStored
                    ? t('mcp.secretKeep')
                    : source && mode === 'create' && source.authSecretSet
                      ? t('mcp.secretNotCopied')
                      : t('mcp.secretHint')
                }
                error={err('authSecret')}
                value={form.authSecret}
                onChange={(v) => set('authSecret', v)}
                isSet={secretStored}
                setText={t('mcp.secretSet')}
                notSetText={t('mcp.secretNotSet')}
              />
            ) : null}
          </FieldSection>
        ) : (
          <FieldSection title={t('mcp.sectionStdio')}>
            <TextField
              id="mcp-command"
              label={t('mcp.command')}
              hint={t('mcp.commandHint')}
              error={err('command')}
              value={form.command}
              onChange={(v) => set('command', v)}
              mono
            />
            <TextField
              id="mcp-args"
              label={t('mcp.args')}
              hint={t('mcp.argsHint')}
              error={err('args')}
              value={form.args}
              onChange={(v) => set('args', v)}
              mono
            />
            <TextAreaField
              id="mcp-env"
              label={t('mcp.env')}
              hint={t('mcp.envHint')}
              error={err('env')}
              value={form.env}
              onChange={(v) => set('env', v)}
              rows={4}
              mono
              placeholder="API_TOKEN=${API_TOKEN}"
            />
          </FieldSection>
        )}
      </FormModal>
      {testing ? <McpValidateModal unsaved={testing} onClose={() => setTesting(null)} /> : null}
    </>
  );
}

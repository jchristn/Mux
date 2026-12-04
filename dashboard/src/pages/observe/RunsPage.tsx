import { useCallback, useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link } from 'react-router';
import { api, runControlApi, runsApi, type RunStateReply, type RunSummaryDto } from '../../api';
import { StatePill } from '../../components/Badges';
import { ConfirmModal } from '../../components/ConfirmModal';
import { CopyableId } from '../../components/CopyButton';
import { DataTable, EmptyState, type Column } from '../../components/DataTable';
import { DetailModal } from '../../components/DetailModal';
import { ErrorBanner } from '../../components/ErrorBanner';
import { Icon } from '../../components/Icon';
import { JsonViewerModal } from '../../components/JsonViewerModal';
import { PageHeader } from '../../components/PageHeader';
import { Loading } from '../../components/Spinner';
import { useMuxEvents } from '../../context/EventsContext';
import { usePageTitle } from '../../context/PageTitleContext';
import { useToast } from '../../context/ToastContext';
import { usePollingFallback } from '../../hooks/usePollingFallback';
import { useServerTable } from '../../hooks/useServerTable';
import { useLocale } from '../../i18n/runtime';
import { formatDateTime, formatDuration, formatList, formatNumber, formatRelativeTime } from '../../lib/format';

type Tone = 'success' | 'warning' | 'danger' | 'info' | 'neutral' | 'accent';
const STATUS: Record<string, [string, Tone]> = {
  running: ['runs.statusRunning', 'info'],
  awaiting_approval: ['runs.statusAwaiting', 'warning'],
  completed: ['runs.statusCompleted', 'success'],
  failed: ['runs.statusFailed', 'danger'],
  canceled: ['runs.statusCanceled', 'neutral'],
};
const TASK_STATUS: Record<string, [string, Tone]> = {
  pending: ['runs.taskPending', 'neutral'],
  in_progress: ['runs.taskInProgress', 'info'],
  completed: ['runs.taskCompleted', 'success'],
  failed: ['runs.taskFailed', 'danger'],
  skipped: ['runs.taskSkipped', 'neutral'],
  blocked: ['runs.taskBlocked', 'warning'],
};
/** Run frames that change the list (WEBSOCKETS_API.md). */
const RUN_EVENTS = [
  'run_started',
  'run_completed',
  'run_canceled',
  'approval_requested',
  'approval_resolved',
  'sessions_changed',
];
/** While a run is active, the list and the open run refresh this often. */
const ACTIVE_POLL_MS = 3000;

/** What a run waits on, as a localized list: "1 approval and 2 questions". */
function useWaiting(): (r: RunSummaryDto) => string {
  const { t } = useTranslation();
  const locale = useLocale();
  return (r) =>
    formatList(
      locale,
      [
        r.pendingApprovalCount ? t('runs.approvals', { count: r.pendingApprovalCount }) : '',
        r.pendingQuestionCount ? t('runs.questions', { count: r.pendingQuestionCount }) : '',
      ].filter(Boolean),
    );
}

function StatusPill({ status, map }: { status: string; map: Record<string, [string, Tone]> }) {
  const { t } = useTranslation();
  const entry = map[status];
  return <StatePill tone={entry?.[1] ?? 'neutral'} label={entry ? t(entry[0]) : status} />;
}

/**
 * Agent runs in this server process, from any surface (chat, VS Code, the API): status, what each is waiting on, the
 * task plan, token and tool counts, and cancellation. Closing the page never cancels a run.
 */
export function RunsPage() {
  const { t } = useTranslation();
  const locale = useLocale();
  const toast = useToast();
  usePageTitle(t('runs.title'));
  const waiting = useWaiting();
  const list = useServerTable<RunSummaryDto>('runs', [], (query) => runsApi.list(api, query));
  const [view, setView] = useState<RunSummaryDto | null>(null);
  const [json, setJson] = useState<RunSummaryDto | null>(null);
  const [cancel, setCancel] = useState<RunSummaryDto | null>(null);
  const rows = list.data?.items ?? [];
  const active = rows.some((r) => !r.isTerminal);
  const reload = list.reload;

  useMuxEvents((event) => {
    if (RUN_EVENTS.includes(event.eventType)) void reload();
  });
  usePollingFallback(() => void reload());
  useEffect(() => {
    if (!active) return;
    const timer = window.setInterval(() => void reload(), ACTIVE_POLL_MS);
    return () => window.clearInterval(timer);
  }, [active, reload]);

  const columns: Column<RunSummaryDto>[] = [
    {
      id: 'started',
      mobile: 'meta',
      header: t('runs.colStarted'),
      pinned: true,
      className: 'nowrap',
      sortValue: (r) => r.startedUtc,
      render: (r) => (
        <span title={formatDateTime(locale, r.startedUtc)}>{formatRelativeTime(locale, r.startedUtc)}</span>
      ),
    },
    {
      id: 'status',
      mobile: 'badge',
      header: t('runs.colStatus'),
      sortValue: (r) => r.status,
      render: (r) => <StatusPill status={r.status} map={STATUS} />,
    },
    {
      id: 'model',
      mobile: 'title',
      header: t('runs.colModel'),
      pinned: true,
      render: (r) => (
        <div className="cell-stack">
          <div className="cell-title mono">{r.model}</div>
          <div className="cell-sub">{r.endpointName}</div>
        </div>
      ),
    },
    {
      id: 'waiting',
      header: t('runs.colWaiting'),
      render: (r) =>
        r.pendingApprovalCount || r.pendingQuestionCount ? <span className="small">{waiting(r)}</span> : null,
    },
    {
      id: 'duration',
      header: t('runs.colDuration'),
      className: 'num',
      hideBelow: 'lg',
      render: (r) =>
        r.completedUtc ? formatDuration(locale, Date.parse(r.completedUtc) - Date.parse(r.startedUtc)) : null,
    },
    {
      id: 'session',
      header: t('runs.colSession'),
      defaultHidden: true,
      render: (r) => <CopyableId value={r.sessionId} />,
    },
    { id: 'runId', header: t('runs.colRunId'), defaultHidden: true, render: (r) => <CopyableId value={r.runId} /> },
  ];

  return (
    <div className="page">
      <PageHeader title={t('runs.title')} subtitle={t('runs.subtitle')} />
      <DataTable
        tableId="runs"
        caption={t('runs.title')}
        columns={columns}
        rows={rows}
        rowKey={(r) => r.runId}
        loading={list.loading && !list.data}
        error={list.error}
        onRetry={list.reload}
        onRefresh={list.reload}
        paging={list.paging}
        onRowClick={setView}
        rowActions={(r) => [
          { label: t('common.view'), icon: 'eye', onSelect: () => setView(r) },
          { label: t('common.viewJson'), icon: 'braces', onSelect: () => setJson(r) },
          {
            label: t('runs.cancel'),
            icon: 'stop',
            danger: true,
            separatorBefore: true,
            disabled: r.isTerminal,
            onSelect: () => setCancel(r),
          },
        ]}
        empty={
          <EmptyState
            icon="activity"
            title={t('runs.empty')}
            body={t('runs.emptyBody')}
            action={
              <Link className="btn btn-primary" to="/chat">
                <Icon name="messages" size={16} />
                {t('runs.startChat')}
              </Link>
            }
          />
        }
      />
      {view ? <RunDetail run={view} onClose={() => setView(null)} onCancel={() => setCancel(view)} /> : null}
      {json ? <JsonViewerModal title={json.runId} value={json} onClose={() => setJson(null)} /> : null}
      {cancel ? (
        <ConfirmModal
          title={t('runs.cancelTitle')}
          body={t('runs.cancelBody', { model: cancel.model })}
          confirmLabel={t('runs.cancel')}
          danger
          onClose={() => setCancel(null)}
          onConfirm={async () => {
            const reply = await runControlApi.cancel(api, cancel.runId);
            toast.success(reply.ok ? t('runs.canceled') : t('runs.cancelNotNeeded', { status: reply.status }));
            setView(null);
            await list.reload();
          }}
        />
      ) : null}
    </div>
  );
}

function RunDetail({ run, onClose, onCancel }: { run: RunSummaryDto; onClose: () => void; onCancel: () => void }) {
  const { t } = useTranslation();
  const locale = useLocale();
  const waiting = useWaiting();
  const [state, setState] = useState<RunStateReply | null>(null);
  const [error, setError] = useState<unknown>(null);
  const load = useCallback(async () => {
    try {
      setState(await runsApi.get(api, run.runId));
      setError(null);
    } catch (e) {
      setError(e);
    }
  }, [run.runId]);

  useEffect(() => {
    void load();
  }, [load]);
  const terminal = state ? state.isTerminal : run.isTerminal;
  useEffect(() => {
    if (terminal) return;
    const timer = window.setInterval(() => void load(), ACTIVE_POLL_MS);
    return () => window.clearInterval(timer);
  }, [terminal, load]);

  if (!state)
    return error ? (
      <DetailModal
        title={run.model}
        id={run.runId}
        onClose={onClose}
        sections={[{ rows: [{ label: t('runs.colStatus'), value: <ErrorBanner error={error} /> }] }]}
      />
    ) : (
      <DetailModal
        title={run.model}
        id={run.runId}
        onClose={onClose}
        sections={[{ rows: [{ label: t('runs.colStatus'), value: <Loading /> }] }]}
      />
    );

  const n = (v: number) => formatNumber(locale, v);
  return (
    <DetailModal
      title={state.model}
      id={state.runId}
      onClose={onClose}
      json={state}
      footer={
        <>
          <Link className="btn" to={'/chat?session=' + encodeURIComponent(state.sessionId)}>
            {t('runs.openChat')}
          </Link>
          {!state.isTerminal ? (
            <button type="button" className="btn btn-danger" onClick={onCancel}>
              <Icon name="stop" size={15} />
              {t('runs.cancel')}
            </button>
          ) : null}
        </>
      }
      sections={[
        {
          title: t('runs.sectionRun'),
          rows: [
            { label: t('runs.colStatus'), value: <StatusPill status={state.status} map={STATUS} /> },
            { label: t('runs.endpoint'), value: state.endpointName },
            { label: t('runs.colStarted'), value: formatDateTime(locale, state.startedUtc) },
            {
              label: t('runs.completed'),
              value: state.completedUtc ? formatDateTime(locale, state.completedUtc) : null,
            },
            { label: t('runs.colSession'), value: <CopyableId value={state.sessionId} /> },
            { label: t('runs.currentTool'), value: state.currentToolName, mono: true },
            { label: t('runs.lastError'), value: state.lastError, block: !!state.lastError },
          ],
        },
        {
          title: t('runs.sectionCounts'),
          rows: [
            { label: t('runs.iterations'), value: n(state.iterationsCompleted) },
            { label: t('runs.toolCalls'), value: n(state.toolCallCount) },
            { label: t('runs.errors'), value: n(state.errorCount) },
            {
              label: t('runs.tokens'),
              value: t('runs.tokensValue', {
                input: n(state.inputTokens),
                output: n(state.outputTokens),
                total: n(state.totalTokens),
              }),
            },
            {
              label: t('runs.colWaiting'),
              value: state.pendingApprovalCount || state.pendingQuestionCount ? waiting(state) : null,
            },
          ],
        },
        {
          title: t('runs.tasksTitle', { done: state.completedTaskCount, total: state.totalTaskCount }),
          rows: state.tasks.length
            ? state.tasks.map((task) => ({
                label: task.title,
                value: <StatusPill status={task.status} map={TASK_STATUS} />,
              }))
            : [{ label: t('runs.tasks'), value: t('runs.noTasks') }],
        },
      ]}
    />
  );
}

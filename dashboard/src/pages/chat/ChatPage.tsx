import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useNavigate, useSearchParams } from 'react-router';
import { mux, type ChatCapabilities, type EndpointDto } from '../../api';
import { EmptyState } from '../../components/DataTable';
import { ErrorBanner } from '../../components/ErrorBanner';
import { Loading } from '../../components/Spinner';
import { useAuth } from '../../context/AuthContext';
import { usePageTitle } from '../../context/PageTitleContext';
import { useToast } from '../../context/ToastContext';
import { useLiveReload } from '../../hooks/useLiveReload';
import { usePersistentState } from '../../hooks/usePersistentState';
import { useLocale } from '../../i18n/runtime';
import { formatDuration, formatNumber } from '../../lib/format';
import { nextId, verdictFor } from './chatModel';
import { ChatToolbar } from './ChatToolbar';
import { Composer, type AttachedFile } from './Composer';
import { BUILTIN_ACTIONS, BUILTIN_VIEWS, builtinEntries, parseCommand, type SlashEntry } from './slash';
import { Transcript, type TranscriptHandlers } from './Transcript';
import { useChat } from './useChat';

/** Chat with the agent on this machine: streaming replies, tools with approvals, questions, plans, and slash commands. */
export function ChatPage() {
  const { t } = useTranslation();
  const locale = useLocale();
  const toast = useToast();
  const navigate = useNavigate();
  const { context } = useAuth();
  const [params, setParams] = useSearchParams();
  const chat = useChat();
  usePageTitle(t('chat.title'));

  const [endpoints, setEndpoints] = useState<EndpointDto[]>([]);
  const [endpointsLoaded, setEndpointsLoaded] = useState(false);
  const [endpoint, setEndpoint] = useState('');
  const [capabilities, setCapabilities] = useState<ChatCapabilities | null>(null);
  const [extraEntries, setExtraEntries] = useState<SlashEntry[]>([]);
  const [customCommands, setCustomCommands] = useState<string[]>([]);
  const [recentFolders, setRecentFolders] = useState<string[]>([]);
  const [folder, setFolder] = useState('');
  const [planMode, setPlanMode] = useState(false);
  const [autoApprove, setAutoApprove] = usePersistentState('mux.dashboard.chat.autoApprove', false);
  const [focusKey, setFocusKey] = useState(0);
  const requestedEndpoint = useRef('');

  const loadEndpoints = useCallback(async () => {
    try {
      const page = await mux.endpoints.listEndpoints({ pageSize: 100 });
      setEndpoints(page.items);
      const requestedName = requestedEndpoint.current;
      requestedEndpoint.current = '';
      setEndpoint((current) => {
        const wanted = requestedName || current;
        if (wanted && page.items.some((e) => e.name === wanted)) return wanted;
        return (page.items.find((e) => e.isDefault) ?? page.items[0])?.name ?? '';
      });
    } catch (error) {
      toast.error(error);
    } finally {
      setEndpointsLoaded(true);
    }
  }, [toast]);

  const loadCompletions = useCallback(async () => {
    const [skills, commands] = await Promise.all([
      mux.skills.listSkills({ enabled: true, pageSize: 100 }).catch(() => null),
      mux.plugins.listCustomCommands({ pageSize: 100 }).catch(() => null),
    ]);
    const entries: SlashEntry[] = [];
    for (const s of skills?.items ?? []) if (s.enabled && s.valid) entries.push({ name: s.name, source: 'skill', description: s.description });
    for (const c of commands?.items ?? []) entries.push({ name: c.name, source: 'command', description: c.description });
    setExtraEntries(entries);
    setCustomCommands((commands?.items ?? []).map((c) => c.name.toLowerCase()));
  }, []);

  useEffect(() => {
    void loadEndpoints();
    void loadCompletions();
    mux.chat.getChatCapabilities().then(setCapabilities, () => setCapabilities(null));
    mux.sessions
      .listSessions({ pageSize: 50 })
      .then((page) => setRecentFolders([...new Set(page.items.map((s) => s.workingDirectory).filter(Boolean))]))
      .catch(() => undefined);
  }, [loadEndpoints, loadCompletions]);
  useLiveReload(['endpoints'], () => void loadEndpoints());
  useLiveReload(['skills', 'hooks'], () => void loadCompletions());

  // ?session=<id> opens a saved conversation (from Sessions, Home, or a shared link).
  const requested = params.get('session') ?? '';
  const { loadSession, sessionId, busy } = chat;
  useEffect(() => {
    if (!requested || requested === sessionId || busy) return;
    void loadSession(requested).then((detail) => {
      if (!detail) return;
      // Continue on the conversation's endpoint when it still exists (loadEndpoints checks).
      requestedEndpoint.current = detail.endpointName;
      void loadEndpoints();
    });
    // Only a changed request loads; the page's own session changes do not.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [requested]);

  // Keep the URL on the open conversation so a reload or a copied link comes back to it.
  useEffect(() => {
    if (sessionId && params.get('session') !== sessionId) setParams({ session: sessionId }, { replace: true });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [sessionId]);

  const entries = useMemo(() => [...builtinEntries(), ...extraEntries], [extraEntries]);
  const approvalsAllowed = context?.toolApprovalAllowed !== false;
  const workingDirectory = chat.workingDirectory || folder;
  const options = () => ({
    endpoint,
    workingDirectory: folder,
    planMode,
    autoApprove: autoApprove && capabilities?.autoApproveTools === true,
  });

  const newChat = () => {
    chat.reset();
    setPlanMode(false);
    requestedEndpoint.current = '';
    setParams({}, { replace: false });
    setFocusKey((k) => k + 1);
  };

  const local = (markdown: string) => chat.pushItem({ kind: 'raw', id: nextId('r'), text: markdown });

  const runCommand = async (text: string): Promise<boolean> => {
    const command = parseCommand(text);
    if (!command) return false;
    const action = BUILTIN_ACTIONS[command.name];
    if (action === 'help') {
      local(t('chat.helpText'));
    } else if (action === 'new') {
      newChat();
    } else if (action === 'stats') {
      const last = chat.state.lastStats;
      if (!last) toast.error(t('chat.noStats'));
      else
        local(
          t('chat.statsText', {
            model: last.model || '-',
            ttft: last.stats.ttftMs >= 0 ? formatDuration(locale, last.stats.ttftMs) : '-',
            streaming: formatDuration(locale, last.stats.streamingMs),
            total: formatDuration(locale, last.stats.totalMs),
            input: formatNumber(locale, last.stats.inputTokens),
            output: formatNumber(locale, last.stats.outputTokens),
            tokens: formatNumber(locale, last.stats.totalTokens),
          }),
        );
    } else if (action === 'compact') {
      if (!sessionId) {
        toast.error(t('chat.compactNothing'));
      } else {
        try {
          await mux.sessions.compactSession(sessionId, endpoint ? { endpoint } : {});
          await loadSession(sessionId, true);
          toast.success(t('chat.compactDone'));
        } catch (error) {
          toast.error(error);
        }
      }
    } else if (action === 'retry') {
      await retry(command.arg);
    } else if (action === 'endpoint') {
      const match = endpoints.find((e) => e.name.toLowerCase() === command.arg.toLowerCase());
      if (!command.arg) local(t('chat.endpointList', { names: endpoints.map((e) => '`' + e.name + '`').join(', ') }));
      else if (!match) toast.error(t('chat.endpointNotFound', { name: command.arg }));
      else {
        setEndpoint(match.name);
        toast.success(t('chat.endpointSwitched', { name: match.name }));
      }
    } else if (BUILTIN_VIEWS[command.name]) {
      navigate(BUILTIN_VIEWS[command.name]);
    } else if (customCommands.includes(command.name)) {
      chat.pushItem({ kind: 'notice', id: nextId('n'), tone: 'info', text: { key: 'chat.commandTerminalOnly', values: { name: command.name } } });
    } else {
      try {
        const reply = await mux.skills.expandSkill({ input: text.trim(), workingDirectory: workingDirectory || null });
        if (!reply.matched) {
          toast.error(t('chat.unknownCommand', { command: '/' + command.name }));
          return true;
        }
        toast.success(t('chat.runningSkill', { name: reply.skill }));
        void chat.send({ display: text.trim(), prompt: reply.prompt }, options());
      } catch (error) {
        toast.error(error);
      }
    }
    return true;
  };

  const retry = async (edited: string) => {
    if (!endpoint) {
      toast.error(t('chat.noEndpointSelected'));
      return;
    }
    const planned = chat.lastTurn.current?.options.planMode ?? planMode;
    try {
      if (!(await chat.retryTurn(edited, { ...options(), planMode: planned }))) toast.error(t('chat.retryNothing'));
    } catch (error) {
      toast.error(error);
    }
  };

  const onSend = (text: string, files: AttachedFile[]): boolean => {
    if (!files.length && text.trim().startsWith('/')) {
      void runCommand(text);
      return true;
    }
    if (!endpoint) {
      toast.error(t('chat.noEndpointSelected'));
      return false;
    }
    const blocks = files.map((f) => f.block).join('\n\n');
    const prompt = blocks ? blocks + '\n\n' + text : text;
    void chat.send({ display: text, prompt }, { ...options(), files: files.map((f) => f.name) });
    return true;
  };

  const handlers: TranscriptHandlers = {
    onDecide: (item, decision) => {
      mux.chat.decideRunApproval(item.runId, item.toolCallId, { runId: item.runId, toolCallId: item.toolCallId, decision: verdictFor(decision, item.suggestedPattern) }).then(
        () => chat.update(item.id, { status: decision }),
        (error) => {
          toast.error(error);
          chat.update(item.id, { status: 'closed' });
        },
      );
    },
    onAnswer: (item, answer) => {
      mux.chat.answerRunQuestion(item.runId, item.questionId, { runId: item.runId, questionId: item.questionId, answers: answer.answers, other: answer.other || null, skip: answer.skip }).then(
        () =>
          chat.update(
            item.id,
            answer.skip
              ? { status: 'skipped' }
              : { status: 'answered', answer: [...answer.answers, answer.other].filter(Boolean).join(', ') },
          ),
        (error) => {
          toast.error(error);
          chat.update(item.id, { status: 'closed' });
        },
      );
    },
    onAcceptPlan: (item) => {
      chat.update(item.id, { status: 'accepted' });
      setPlanMode(false);
      void chat.send({ display: t('chat.planGo'), prompt: item.executionPrompt }, { ...options(), planMode: false });
    },
    onRevisePlan: (item) => {
      chat.update(item.id, { status: 'rejected' });
      setPlanMode(true);
      setFocusKey((k) => k + 1);
    },
    onRetry: () => {
      const last = chat.lastTurn.current;
      if (last) void chat.send(last.prompt, { ...last.options, endpoint });
    },
    onRetryTurn: () => void retry(''),
  };

  const run = chat.state.run;
  const noEndpoints = endpointsLoaded && endpoints.length === 0;
  return (
    <div className="chat-page" data-testid="chat-page">
      <ChatToolbar
        endpoints={endpoints}
        endpoint={endpoint}
        onEndpoint={setEndpoint}
        folder={chat.workingDirectory || folder}
        onFolder={setFolder}
        folderLocked={!!chat.sessionId}
        recentFolders={recentFolders}
        planMode={planMode}
        onPlanMode={setPlanMode}
        autoApprove={autoApprove}
        onAutoApprove={setAutoApprove}
        capabilities={capabilities}
        contextPercent={chat.state.contextRemainingPercent}
        busy={chat.busy}
        mirrored={!!run?.mirrored}
        onNew={newChat}
        title={chat.title || (chat.sessionId ? t('chat.untitled') : t('chat.newConversation'))}
      />
      {chat.sessionError ? (
        <div className="chat-column">
          <ErrorBanner title={t('chat.sessionLoadFailed')} error={chat.sessionError} onRetry={() => void loadSession(requested)} />
        </div>
      ) : null}
      {chat.loadingSession ? (
        <Loading />
      ) : (
        <Transcript
          items={chat.state.items}
          busy={chat.busy}
          ownRunId={run && !run.mirrored ? run.runId : ''}
          approvalsAllowed={approvalsAllowed}
          handlers={handlers}
          empty={
            noEndpoints ? (
              <EmptyState
                icon="plug"
                title={t('chat.noEndpointsTitle')}
                body={t('chat.noEndpointsBody')}
                action={
                  <Link className="btn btn-primary" to="/endpoints">
                    {t('chat.addEndpoint')}
                  </Link>
                }
              />
            ) : (
              <EmptyState icon="messages" title={t('chat.emptyTitle')} body={t('chat.emptyBody')} />
            )
          }
        />
      )}
      <div className="chat-column">
        <Composer
          busy={chat.busy}
          disabled={chat.loadingSession || noEndpoints || !!run?.mirrored}
          entries={entries}
          endpoints={endpoints.map((e) => e.name)}
          workingDirectory={workingDirectory}
          endpoint={endpoint}
          onSend={onSend}
          onStop={chat.stop}
          onSendNow={run && !run.mirrored ? (text) => void chat.steer(text) : undefined}
          focusKey={focusKey}
        />
      </div>
    </div>
  );
}

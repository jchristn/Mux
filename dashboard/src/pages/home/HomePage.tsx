import { useCallback, useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useNavigate } from 'react-router';
import {
  mux,
  type OverviewDto,
  type RequestHistoryEntry,
  type RequestHistorySummary,
} from '../../api';
import { ActivityChart, RangeSelector } from '../../components/ActivityChart';
import { MethodBadge, StatePill, StatusCodeBadge } from '../../components/Badges';
import { CopyButton } from '../../components/CopyButton';
import { ErrorBanner } from '../../components/ErrorBanner';
import { Icon } from '../../components/Icon';
import { Kpi } from '../../components/Kpi';
import { PageHeader } from '../../components/PageHeader';
import { Loading } from '../../components/Spinner';
import { usePageTitle } from '../../context/PageTitleContext';
import { useServerInfo } from '../../context/ServerInfoContext';
import { useLiveReload } from '../../hooks/useLiveReload';
import { useLocale } from '../../i18n/runtime';
import { rangeToParams, type RangeId } from '../../lib/activityRange';
import { formatDuration, formatNumber, formatRelativeTime } from '../../lib/format';
import { UpdateBanner } from './UpdateBanner';

interface Panel<T> {
  data: T | null;
  error: unknown;
}

const empty = <T,>(): Panel<T> => ({ data: null, error: null });

/** The command center: KPIs, server health, activity, failures, recent sessions, quick actions, external services. */
export function HomePage() {
  const { t } = useTranslation();
  const locale = useLocale();
  const navigate = useNavigate();
  const { health } = useServerInfo();
  usePageTitle(t('home.title'));
  const [rangeId, setRangeId] = useState<RangeId>('day');
  const [params, setParams] = useState(() => rangeToParams('day'));
  const [overview, setOverview] = useState<Panel<OverviewDto>>(empty);
  const [summary, setSummary] = useState<Panel<RequestHistorySummary>>(empty);
  const [day, setDay] = useState<Panel<RequestHistorySummary>>(empty);
  const [failures, setFailures] = useState<Panel<RequestHistoryEntry[]>>(empty);
  const [loaded, setLoaded] = useState(false);

  const load = useCallback(async () => {
    const range = rangeToParams(rangeId);
    setParams(range);
    const dayRange = rangeToParams('day');
    const settle = async <T,>(promise: Promise<T>, set: (panel: Panel<T>) => void) => {
      try {
        set({ data: await promise, error: null });
      } catch (error) {
        set({ data: null, error });
      }
    };
    await Promise.all([
      settle(mux.overview.getOverview(), setOverview),
      settle(mux.requestHistory.summarizeRequestHistory(range), setSummary),
      settle(mux.requestHistory.summarizeRequestHistory({ ...dayRange, bucketMinutes: 1440 }), setDay),
      settle(
        mux.requestHistory.listRequestHistory({ failed: true, pageSize: 5 }).then((page) => page.items),
        setFailures,
      ),
    ]);
    setLoaded(true);
  }, [rangeId]);

  useEffect(() => {
    void load();
  }, [load]);
  useLiveReload(['endpoints', 'sessions', 'mcpServers', 'prompts', 'subagents', 'skills', 'settings'], () => void load());

  if (!loaded) return <Loading />;
  const o = overview.data;
  const dayTotals = day.data;
  const anyFailed = [overview, summary, day, failures].some((p) => p.error);

  return (
    <div className="page home">
      <PageHeader title={t('home.title')} subtitle={t('home.subtitle')} />
      <UpdateBanner />
      {anyFailed ? <ErrorBanner title={t('home.partialFailure')} error={overview.error ?? summary.error ?? failures.error ?? day.error} onRetry={load} /> : null}

      <div className="kpis" data-testid="home-kpis">
        <Kpi label={t('home.kpiEndpoints')} value={o ? formatNumber(locale, o.endpoints) : '-'} to="/endpoints" />
        <Kpi label={t('home.kpiSessions')} value={o ? formatNumber(locale, o.sessions) : '-'} to="/sessions" />
        <Kpi label={t('home.kpiMcp')} value={o ? formatNumber(locale, o.mcpServers) : '-'} to="/mcp-servers" />
        <Kpi
          label={t('home.kpiSkills')}
          value={o ? t('home.kpiSkillsValue', { enabled: o.skillsEnabled, total: o.skillsTotal }) : '-'}
          to="/skills"
          tone={o && o.skillsInvalid > 0 ? 'warning' : undefined}
        />
        <Kpi label={t('home.kpiSubagents')} value={o ? formatNumber(locale, o.subagents) : '-'} to="/subagents" />
        <Kpi label={t('home.kpiRequests')} value={dayTotals ? formatNumber(locale, dayTotals.totalCount) : '-'} to="/requests" />
        <Kpi
          label={t('home.kpiFailures')}
          value={dayTotals ? formatNumber(locale, dayTotals.totalFailure) : '-'}
          to="/requests?failed=true"
          tone={dayTotals && dayTotals.totalFailure > 0 ? 'danger' : undefined}
        />
        <Kpi label={t('home.kpiLatency')} value={dayTotals ? formatDuration(locale, dayTotals.averageDurationMs) : '-'} />
      </div>

      <div className="home-grid">
        <section className="panel" aria-labelledby="home-health">
          <h2 id="home-health" className="section-title">
            {t('home.health')}
          </h2>
          <p className="muted small">{t('home.healthHint')}</p>
          <dl className="kv-grid">
            <div className="kv-row">
              <dt>{t('home.version')}</dt>
              <dd className="mono">{o?.version ?? health?.version}</dd>
            </div>
            <div className="kv-row">
              <dt>{t('home.uptime')}</dt>
              <dd className="mono">{o?.uptime ?? health?.uptime}</dd>
            </div>
            <div className="kv-row">
              <dt>{t('home.configDir')}</dt>
              <dd className="mono copyable">
                <span className="truncate">{o?.configDir}</span>
                {o?.configDir ? <CopyButton value={o.configDir} label={t('home.configDir')} /> : null}
              </dd>
            </div>
            <div className="kv-row">
              <dt>{t('home.auth')}</dt>
              <dd>{o ? (o.authEnabled ? t('home.authOn') : t('home.authOff')) : null}</dd>
            </div>
            <div className="kv-row">
              <dt>{t('home.features')}</dt>
              <dd className="chips">
                {(health?.features ?? []).map((f) => (
                  <span key={f} className="chip mono">
                    {f}
                  </span>
                ))}
              </dd>
            </div>
          </dl>
        </section>

        <section className="panel" aria-labelledby="home-default">
          <h2 id="home-default" className="section-title">
            {t('home.defaultEndpoint')}
          </h2>
          <p className="muted small">{t('home.defaultEndpointHint')}</p>
          {o?.defaultEndpoint ? (
            <dl className="kv-grid">
              <div className="kv-row">
                <dt>{t('endpoints.name')}</dt>
                <dd>
                  <Link to="/endpoints">{o.defaultEndpoint}</Link>
                </dd>
              </div>
              <div className="kv-row">
                <dt>{t('endpoints.adapter')}</dt>
                <dd className="mono">{o.defaultAdapter}</dd>
              </div>
              <div className="kv-row">
                <dt>{t('endpoints.model')}</dt>
                <dd className="mono">{o.defaultModel}</dd>
              </div>
              <div className="kv-row">
                <dt>{t('home.activePrompt')}</dt>
                <dd>{o.activePrompt ? <Link to="/prompts">{o.activePrompt}</Link> : t('common.none')}</dd>
              </div>
            </dl>
          ) : (
            <p className="muted">{t('home.noDefault')}</p>
          )}
        </section>
      </div>

      <section className="panel" aria-labelledby="home-activity">
        <div className="chart-head">
          <div>
            <h2 id="home-activity" className="section-title">
              {t('home.activity')}
            </h2>
            <p className="muted small">{t('home.activityHint')}</p>
          </div>
          <RangeSelector value={rangeId} onChange={setRangeId} />
        </div>
        <ActivityChart
          summary={summary.data}
          params={params}
          rangeId={rangeId}
          onBucketClick={(bucket) =>
            navigate('/requests?fromUtc=' + encodeURIComponent(bucket.bucketStartUtc) + '&toUtc=' + encodeURIComponent(bucket.bucketEndUtc))
          }
        />
      </section>

      <div className="home-grid">
        <section className="panel" aria-labelledby="home-attention">
          <h2 id="home-attention" className="section-title">
            {t('home.attention')}
          </h2>
          {o && o.notices.length ? (
            <ul className="notice-list">
              {o.notices.map((n, i) => (
                <li key={i}>
                  <StatePill
                    tone={n.level === 'warning' ? 'warning' : n.level === 'error' ? 'danger' : 'info'}
                    label={n.level === 'warning' || n.level === 'error' ? t('home.noticeWarning') : t('home.noticeInfo')}
                  />
                  <span>{n.text}</span>
                </li>
              ))}
            </ul>
          ) : (
            <p className="muted">{t('home.attentionNone')}</p>
          )}
          <h3 className="section-title">{t('home.recentFailures')}</h3>
          {failures.data && failures.data.length ? (
            <ul className="failure-list" data-testid="home-failures">
              {failures.data.map((f) => (
                <li key={f.id}>
                  <MethodBadge method={f.method} />
                  <StatusCodeBadge code={f.statusCode} />
                  <Link className="mono truncate" to={'/requests?requestId=' + encodeURIComponent(f.requestId)}>
                    {f.path}
                  </Link>
                  <span className="muted small" title={f.createdUtc}>
                    {formatRelativeTime(locale, f.createdUtc)}
                  </span>
                </li>
              ))}
            </ul>
          ) : (
            <p className="muted">{t('home.recentFailuresNone')}</p>
          )}
          <Link className="btn btn-sm" to="/requests?failed=true">
            {t('home.viewAllFailures')}
          </Link>
        </section>

        <section className="panel" aria-labelledby="home-recent">
          <div className="chart-head">
            <h2 id="home-recent" className="section-title">
              {t('home.recentSessions')}
            </h2>
            <Link className="btn btn-sm" to="/sessions">
              {t('home.allSessions')}
            </Link>
          </div>
          {o && o.recentSessions.length ? (
            <ul className="session-list">
              {o.recentSessions.map((s) => (
                <li key={s.id}>
                  <Link to={'/chat?session=' + encodeURIComponent(s.id)} className="truncate">
                    {s.title || s.id}
                  </Link>
                  <span className="muted small mono">{s.model}</span>
                  <span className="muted small">{t('home.messages', { count: s.messageCount })}</span>
                  <span className="muted small" title={s.updatedUtc}>
                    {formatRelativeTime(locale, s.updatedUtc)}
                  </span>
                </li>
              ))}
            </ul>
          ) : (
            <p className="muted">{t('home.recentSessionsNone')}</p>
          )}
        </section>
      </div>

      <section aria-labelledby="home-actions">
        <h2 id="home-actions" className="section-title">
          {t('home.quickActions')}
        </h2>
        <div className="cta-grid">
          <Link className="cta" to="/chat">
            <Icon name="messages" />
            <span className="cta-title">{t('home.actionChat')}</span>
            <span className="muted small">{t('home.actionChatHint')}</span>
          </Link>
          <Link className="cta" to="/endpoints">
            <Icon name="plug" />
            <span className="cta-title">{t('home.actionEndpoint')}</span>
            <span className="muted small">{t('home.actionEndpointHint')}</span>
          </Link>
          <Link className="cta" to="/skills">
            <Icon name="tool" />
            <span className="cta-title">{t('home.actionSkills')}</span>
            <span className="muted small">{t('home.actionSkillsHint')}</span>
          </Link>
          <Link className="cta" to="/explorer">
            <Icon name="terminal" />
            <span className="cta-title">{t('home.actionExplorer')}</span>
            <span className="muted small">{t('home.actionExplorerHint')}</span>
          </Link>
        </div>
      </section>

      <section className="panel" aria-labelledby="home-external" data-testid="home-external">
        <h2 id="home-external" className="section-title">
          {t('home.external')}
        </h2>
        <p className="muted small">{t('home.externalHint')}</p>
        {o?.observability?.services.length ? (
          <ul className="service-list">
            {o.observability.services.map((s) => (
              <li key={s.kind + s.url}>
                <span className="cell-title">{s.name}</span>
                <a className="mono" href={s.url} target="_blank" rel="noreferrer" title={t('home.externalOpen', { name: s.name })}>
                  {s.url}
                </a>
                <CopyButton value={s.url} label={s.name} />
                {s.credentials ? (
                  <span className="muted small">
                    {t('home.credentials')} <span className="mono">{s.credentials}</span>
                  </span>
                ) : null}
              </li>
            ))}
          </ul>
        ) : (
          <p className="muted">{t('home.externalNone')}</p>
        )}
      </section>
    </div>
  );
}

import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useSearchParams } from 'react-router';
import {
  api,
  ApiError,
  healthApi,
  settingsApi,
  type SettingsFieldsResponse,
  type SettingsUpdateResponse,
} from '../../api';
import { Banner } from '../../components/Banner';
import { CodeBlock } from '../../components/CodeBlock';
import { Collapsible } from '../../components/Collapsible';
import { ConfirmModal } from '../../components/ConfirmModal';
import { ErrorBanner } from '../../components/ErrorBanner';
import { Icon } from '../../components/Icon';
import { PageHeader } from '../../components/PageHeader';
import { Loading } from '../../components/Spinner';
import { usePageTitle } from '../../context/PageTitleContext';
import { useToast } from '../../context/ToastContext';
import { useLiveReload } from '../../hooks/useLiveReload';
import { serverProblems, type DraftValue, type FieldProblem } from '../../lib/settingsForm';
import { CloudPanel } from './CloudPanel';
import { SearchPanel } from './SearchPanel';
import { SettingField } from './SettingField';
import {
  changesByTab,
  draftFromFields,
  GROUP_TITLES,
  groupsFor,
  rebaseDraft,
  settingsPatch,
  SETTINGS_TABS,
  TAB_HINTS,
  type SettingsTab,
} from './settingsModel';

const RESTART_WAIT_MS = 90_000;

/**
 * Settings: every field of settings.json the server describes (`GET /settings/fields`), on one tab per section, plus
 * Mux Cloud and web search. Saves send only the changed fields with `PATCH /settings`; restart-only changes keep a
 * banner up until the server restarts (`POST /restart`, then health polling until a new process answers).
 */
export function SettingsPage() {
  const { t } = useTranslation();
  const toast = useToast();
  usePageTitle(t('settings.title'));
  const [params, setParams] = useSearchParams();
  const requested = params.get('tab') as SettingsTab | null;
  const tab: SettingsTab =
    requested && (SETTINGS_TABS as readonly string[]).includes(requested) ? requested : 'general';
  const [data, setData] = useState<SettingsFieldsResponse | null>(null);
  const [error, setError] = useState<unknown>(null);
  const [initial, setInitial] = useState<Record<string, DraftValue>>({});
  const [draft, setDraft] = useState<Record<string, DraftValue>>({});
  const [problems, setProblems] = useState<Record<string, FieldProblem>>({});
  const [saveError, setSaveError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);
  const [confirmRestart, setConfirmRestart] = useState(false);
  const [restart, setRestart] = useState<'idle' | 'waiting' | 'slow'>('idle');
  const [changedElsewhere, setChangedElsewhere] = useState(false);

  const fields = useMemo(() => data?.fields ?? [], [data]);
  const pending = useMemo(() => settingsPatch(fields, initial, draft), [fields, initial, draft]);
  const dirty = pending.changed.length > 0 || Object.keys(pending.problems).length > 0;
  const dirtyRef = useRef(dirty);
  dirtyRef.current = dirty;

  const accept = useCallback((value: SettingsFieldsResponse) => {
    const values = draftFromFields(value.fields);
    setData(value);
    setInitial(values);
    setDraft(values);
    setProblems({});
    setChangedElsewhere(false);
  }, []);

  const load = useCallback(async () => {
    setError(null);
    try {
      accept(await settingsApi.fields(api));
    } catch (e) {
      setError(e);
    }
  }, [accept]);

  useEffect(() => {
    void load();
  }, [load]);

  useLiveReload(['settings'], () => {
    if (restart !== 'idle' || saving) return;
    if (dirtyRef.current) setChangedElsewhere(true);
    else void load();
  });

  /** A save from a panel (remote approval): take the new values, keep the user's other unsaved edits. */
  const acceptPartial = (response: SettingsUpdateResponse) => {
    const nextInitial = draftFromFields(response.fields);
    setDraft((d) => rebaseDraft(initial, d, nextInitial, response.changed));
    setInitial(nextInitial);
    setData(response);
  };

  const setValue = (path: string, value: DraftValue) => {
    setDraft((d) => ({ ...d, [path]: value }));
    setProblems((p) => {
      if (!(path in p)) return p;
      const next = { ...p };
      delete next[path];
      return next;
    });
  };

  const save = async (event?: { preventDefault: () => void }) => {
    event?.preventDefault();
    setSaveError(null);
    if (Object.keys(pending.problems).length) {
      setProblems(pending.problems);
      setSaveError('settings.invalid');
      return;
    }
    if (!pending.changed.length) return;
    setSaving(true);
    try {
      const result = await settingsApi.patch(api, pending.patch);
      accept(result);
      toast.success(result.restartRequired.length ? t('settings.savedRestart') : t('settings.saved'));
    } catch (e) {
      const fromServer = serverProblems(e, fields);
      if (Object.keys(fromServer).length) {
        setProblems(fromServer);
        setSaveError('settings.invalid');
      } else if (e instanceof ApiError && e.code === 'SettingsNotWritable') {
        setSaveError('errors.SettingsNotWritable');
      } else {
        toast.error(e);
      }
    } finally {
      setSaving(false);
    }
  };

  const doRestart = async () => {
    const before = await healthApi.get(api).catch(() => null);
    await settingsApi.restart(api);
    setRestart('waiting');
    const deadline = Date.now() + RESTART_WAIT_MS;
    const poll = async () => {
      const now = await healthApi.get(api).catch(() => null);
      if (now && (!before || now.startedUtc !== before.startedUtc || now.pid !== before.pid)) {
        setRestart('idle');
        toast.success(t('settings.restarted'));
        void load();
        return;
      }
      if (Date.now() > deadline) {
        setRestart('slow');
        return;
      }
      window.setTimeout(() => void poll(), 1000);
    };
    window.setTimeout(() => void poll(), 1000);
  };

  const shownProblems = { ...problems };
  for (const [path, problem] of Object.entries(pending.problems)) shownProblems[path] ??= problem;
  const counts = changesByTab(fields, pending);
  const pendingRestart = data?.pendingRestart ?? [];
  const locked = restart !== 'idle' || saving;
  const groups = groupsFor(fields, tab);

  const tabLabel = (id: SettingsTab) => t('settings.sections.' + id);

  return (
    <div className="page settings-page">
      <PageHeader
        title={t('settings.title')}
        subtitle={t('settings.subtitle')}
        actions={
          <button
            type="button"
            className="btn"
            onClick={() => setConfirmRestart(true)}
            disabled={!data?.restartAvailable || restart === 'waiting'}
            title={data && !data.restartAvailable ? t('errors.RestartUnavailable') : undefined}
          >
            <Icon name="refresh" size={16} />
            {t('settings.restart')}
          </button>
        }
      />
      {error ? <ErrorBanner error={error} onRetry={load} /> : null}
      {!data && !error ? <Loading /> : null}
      {restart === 'waiting' ? (
        <Banner tone="info" title={t('settings.restarting')}>
          {t('settings.restartingBody')}
        </Banner>
      ) : null}
      {restart === 'slow' ? (
        <Banner tone="warning" title={t('settings.restartSlow')}>
          <button type="button" className="btn btn-sm" onClick={() => void load().then(() => setRestart('idle'))}>
            {t('common.retry')}
          </button>
        </Banner>
      ) : null}
      {pendingRestart.length && restart === 'idle' ? (
        <Banner tone="warning" title={t('settings.pendingTitle', { count: pendingRestart.length })} icon="alert">
          {data?.restartAvailable ? t('settings.pendingBody') : t('settings.pendingManual')}
          <span className="setting-meta">
            {pendingRestart.map((p) => (
              <span key={p} className="mono">
                {p}
              </span>
            ))}
          </span>
        </Banner>
      ) : null}
      {changedElsewhere ? (
        <Banner tone="info" title={t('settings.changedElsewhere')}>
          <button type="button" className="btn btn-sm" onClick={() => void load()}>
            {t('settings.reloadDiscard')}
          </button>
        </Banner>
      ) : null}

      {data ? (
        <>
          <div className="tabs settings-tabs" role="tablist" aria-label={t('settings.title')}>
            {SETTINGS_TABS.map((id) => (
              <button
                key={id}
                type="button"
                role="tab"
                id={'settings-tab-' + id}
                aria-selected={tab === id}
                aria-controls="settings-tabpanel"
                onClick={() => setParams(id === 'general' ? {} : { tab: id }, { replace: true })}
              >
                {tabLabel(id)}
                {counts[id] ? (
                  <span className="tab-count" aria-label={t('settings.unsavedCount', { count: counts[id] })}>
                    {counts[id]}
                  </span>
                ) : null}
              </button>
            ))}
          </div>
          <div id="settings-tabpanel" role="tabpanel" aria-labelledby={'settings-tab-' + tab} className="form-stack">
            <p className="muted small">{t(TAB_HINTS[tab])}</p>
            {tab === 'cloud' ? (
              <CloudPanel fields={fields} disabled={locked} onSettingsChanged={acceptPartial} />
            ) : null}
            {tab === 'search' ? <SearchPanel disabled={locked} /> : null}
            {groups.length ? (
              <form className="form-stack" onSubmit={save} noValidate id="settings-form">
                {groups.map((group) => (
                  <fieldset key={group.group ?? 'all'} className="panel form-stack settings-group">
                    <legend className="section-title">
                      {group.group
                        ? t(GROUP_TITLES[group.group])
                        : tab === 'cloud'
                          ? t('settings.cloudConnection')
                          : tabLabel(tab)}
                    </legend>
                    <div className="form-grid form-grid-2">
                      {group.fields.map((field) => (
                        <SettingField
                          key={field.path}
                          field={field}
                          value={draft[field.path] ?? ''}
                          problem={shownProblems[field.path]}
                          disabled={locked}
                          onChange={(value) => setValue(field.path, value)}
                        />
                      ))}
                    </div>
                  </fieldset>
                ))}
              </form>
            ) : null}
          </div>
          <Collapsible title={t('settings.rawTitle')} copyValue={JSON.stringify(fields, null, 2)} defaultOpen={false}>
            <CodeBlock text={JSON.stringify(fields, null, 2)} pretty />
          </Collapsible>
        </>
      ) : null}

      {data && (dirty || saveError) ? (
        <div className="save-bar" role="region" aria-label={t('settings.saveBar')}>
          {saveError ? <span className="field-error">{t(saveError)}</span> : null}
          <span className="muted small">{t('settings.unsavedCount', { count: pending.changed.length })}</span>
          <button
            type="button"
            className="btn"
            disabled={saving}
            onClick={() => {
              setDraft(initial);
              setProblems({});
              setSaveError(null);
            }}
          >
            {t('settings.discard')}
          </button>
          <button
            type="submit"
            form={groups.length ? 'settings-form' : undefined}
            className="btn btn-primary"
            disabled={locked || !dirty}
            onClick={groups.length ? undefined : (e) => void save(e)}
            data-testid="settings-save"
          >
            {saving ? t('common.saving') : t('common.save')}
          </button>
        </div>
      ) : null}

      {confirmRestart ? (
        <ConfirmModal
          title={t('settings.restartTitle')}
          body={dirty ? t('settings.restartBodyUnsaved') : t('settings.restartBody')}
          confirmLabel={t('settings.restart')}
          danger
          onClose={() => setConfirmRestart(false)}
          onConfirm={async () => {
            try {
              await doRestart();
            } catch (e) {
              toast.error(e);
            }
          }}
        />
      ) : null}
    </div>
  );
}

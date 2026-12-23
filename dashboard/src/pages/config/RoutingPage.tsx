import { useCallback, useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { mux, type RoutingProfile, type RoutingRule, type RoutingSettingsDto } from '../../api';
import type { MenuItem } from '../../components/ActionMenu';
import { StatePill } from '../../components/Badges';
import { Banner } from '../../components/Banner';
import { ConfirmModal } from '../../components/ConfirmModal';
import { DataTable, type Column } from '../../components/DataTable';
import { NumberField, SelectField, TextField } from '../../components/Fields';
import { FormModal } from '../../components/FormModal';
import { PageHeader } from '../../components/PageHeader';
import { usePageTitle } from '../../context/PageTitleContext';
import { useToast } from '../../context/ToastContext';
import { useLiveReload } from '../../hooks/useLiveReload';
import { moveRule, putRule, removeRule } from './approvalRulesModel';
import {
  activeAfterRemove,
  CALL_KINDS,
  describeWhen,
  draftOf,
  formatUsd,
  makeRule,
  putProfile,
  ruleLabel,
  validateDraft,
  validateProfileName,
  type RuleDraft,
} from './routingModel';

interface Row {
  index: number;
  rule: RoutingRule;
}

type Dialog =
  | { mode: 'rule'; index: number | null }
  | { mode: 'profile'; name: string | null }
  | { mode: 'deleteRule'; index: number }
  | { mode: 'deleteProfile' };

/**
 * Model routing: the profiles in routing.json, each an ordered list of rules that send a model call to an endpoint by
 * mode, subagent, call kind, context use, or today's spend (the first match wins), plus the active profile, the spend
 * caps, and today's spend. The same file the terminal `/routing` view and the desktop Routing window edit.
 */
export function RoutingPage() {
  const { t } = useTranslation();
  const toast = useToast();
  usePageTitle(t('routing.title'));
  const [data, setData] = useState<RoutingSettingsDto | null>(null);
  const [selected, setSelected] = useState<string | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<unknown>(null);
  const [dialog, setDialog] = useState<Dialog | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    try {
      const next = await mux.settings.getRoutingSettings();
      setData(next);
      setSelected((current) =>
        current && next.profiles.some((p) => p.name === current)
          ? current
          : (next.activeProfile ?? next.profiles[0]?.name ?? null),
      );
      setError(null);
    } catch (e) {
      setError(e);
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);
  useLiveReload(['settings', 'routing'], () => void load());

  const profiles = data?.profiles ?? [];
  const profile = profiles.find((p) => p.name === selected) ?? null;
  const rules = profile?.rules ?? [];

  const save = async (nextProfiles: RoutingProfile[], active: string | null | undefined) => {
    const saved = await mux.settings.putRoutingSettings({ activeProfile: active ?? null, profiles: nextProfiles });
    setData(saved);
    toast.success(t('routing.saved'));
    return saved;
  };
  const saveRules = (next: RoutingRule[]) =>
    save(putProfile(profiles, profile!.name, { ...profile!, rules: next }), data?.activeProfile);
  const saveOrToast = (p: Promise<unknown>) => p.catch((e) => toast.error(e));

  const columns: Column<Row>[] = [
    { id: 'n', header: '#', className: 'num', mobile: 'meta', render: (r) => String(r.index + 1) },
    {
      id: 'name',
      header: t('routing.colRule'),
      pinned: true,
      mobile: 'title',
      render: (r) => ruleLabel(r.rule, r.index),
    },
    {
      id: 'when',
      header: t('routing.colWhen'),
      className: 'mono',
      render: (r) => describeWhen(r.rule) ?? <StatePill tone="accent" label={t('routing.catchAll')} />,
    },
    {
      id: 'endpoint',
      header: t('routing.colEndpoint'),
      mobile: 'badge',
      className: 'mono',
      render: (r) => r.rule.endpoint,
    },
  ];

  const actions = (r: Row): MenuItem[] => [
    { label: t('common.edit'), icon: 'edit', onSelect: () => setDialog({ mode: 'rule', index: r.index }) },
    {
      label: t('routing.moveUp'),
      icon: 'chevronUp',
      disabled: r.index === 0,
      onSelect: () => void saveOrToast(saveRules(moveRule(rules, r.index, r.index - 1))),
    },
    {
      label: t('routing.moveDown'),
      icon: 'chevronDown',
      disabled: r.index === rules.length - 1,
      onSelect: () => void saveOrToast(saveRules(moveRule(rules, r.index, r.index + 1))),
    },
    {
      label: t('common.delete'),
      icon: 'trash',
      danger: true,
      separatorBefore: true,
      onSelect: () => setDialog({ mode: 'deleteRule', index: r.index }),
    },
  ];

  const limits = data?.limits ?? {};
  const cap = (v: number | null | undefined) => (v == null ? t('routing.capOff') : formatUsd(v));

  return (
    <div className="page">
      <PageHeader title={t('routing.title')} subtitle={t('routing.subtitle')} />
      {(data?.warnings ?? []).map((w) => (
        <Banner key={w} tone="warning">
          {w}
        </Banner>
      ))}
      <p className="muted small" data-testid="routing-spend">
        {t('routing.spendLine', {
          today: formatUsd(data?.spendTodayUsd ?? 0),
          run: cap(limits.maxRunUsd),
          day: cap(limits.maxDailyUsd),
        })}
      </p>
      <div className="toolbar">
        <SelectField
          id="routing-active"
          label={t('routing.active')}
          hint={t('routing.activeHint')}
          value={data?.activeProfile ?? ''}
          onChange={(v) => void saveOrToast(save(profiles, v || null))}
          options={[['', t('routing.off')], ...profiles.map((p): [string, string] => [p.name, p.name])]}
        />
        <SelectField
          id="routing-edit"
          label={t('routing.editing')}
          value={selected ?? ''}
          onChange={(v) => setSelected(v || null)}
          options={profiles.map((p): [string, string] => [p.name, p.name])}
        />
        <button type="button" className="btn" onClick={() => setDialog({ mode: 'profile', name: null })}>
          {t('routing.addProfile')}
        </button>
        {profile ? (
          <>
            <button type="button" className="btn" onClick={() => setDialog({ mode: 'profile', name: profile.name })}>
              {t('routing.renameProfile')}
            </button>
            <button type="button" className="btn danger" onClick={() => setDialog({ mode: 'deleteProfile' })}>
              {t('routing.deleteProfile')}
            </button>
          </>
        ) : null}
      </div>
      {profile ? (
        <DataTable
          tableId="routing-rules"
          caption={t('routing.rulesOf', { name: profile.name })}
          columns={columns}
          rows={rules.map((rule, index) => ({ index, rule }))}
          rowKey={(r) => String(r.index)}
          loading={loading}
          error={error}
          onRetry={load}
          onRefresh={load}
          onRowClick={(r) => setDialog({ mode: 'rule', index: r.index })}
          rowActions={actions}
          addLabel={t('routing.addRule')}
          onAdd={() => setDialog({ mode: 'rule', index: null })}
          empty={t('routing.emptyRules')}
        />
      ) : (
        <p className="muted" data-testid="routing-empty">
          {loading ? null : t('routing.empty')}
        </p>
      )}
      {dialog?.mode === 'rule' && profile ? (
        <RuleModal
          rule={dialog.index === null ? null : (rules[dialog.index] ?? null)}
          endpoints={data?.endpoints ?? []}
          onClose={() => setDialog(null)}
          onSubmit={async (rule) => {
            await saveRules(putRule(rules, dialog.index, rule));
            setDialog(null);
          }}
        />
      ) : null}
      {dialog?.mode === 'profile' ? (
        <ProfileModal
          name={dialog.name}
          profiles={profiles}
          onClose={() => setDialog(null)}
          onSubmit={async (name, description) => {
            const existing = dialog.name === null ? null : profiles.find((p) => p.name === dialog.name);
            const next: RoutingProfile = { name, description: description || null, rules: existing?.rules ?? [] };
            const renamedActive =
              dialog.name !== null && data?.activeProfile === dialog.name ? name : data?.activeProfile;
            await save(putProfile(profiles, dialog.name, next), renamedActive);
            setSelected(name);
            setDialog(null);
          }}
        />
      ) : null}
      {dialog?.mode === 'deleteRule' && profile ? (
        <ConfirmModal
          title={t('routing.deleteRuleTitle', { n: dialog.index + 1 })}
          body={t('routing.deleteBody')}
          confirmLabel={t('common.delete')}
          danger
          onClose={() => setDialog(null)}
          onConfirm={async () => {
            await saveRules(removeRule(rules, dialog.index));
          }}
        />
      ) : null}
      {dialog?.mode === 'deleteProfile' && profile ? (
        <ConfirmModal
          title={t('routing.deleteProfileTitle', { name: profile.name })}
          body={t('routing.deleteBody')}
          confirmLabel={t('common.delete')}
          danger
          onClose={() => setDialog(null)}
          onConfirm={async () => {
            await save(
              profiles.filter((p) => p.name !== profile.name),
              activeAfterRemove(data?.activeProfile, profile.name),
            );
          }}
        />
      ) : null}
    </div>
  );
}

function RuleModal({
  rule,
  endpoints,
  onClose,
  onSubmit,
}: {
  rule: RoutingRule | null;
  endpoints: string[];
  onClose: () => void;
  onSubmit: (rule: RoutingRule) => Promise<void>;
}) {
  const { t } = useTranslation();
  const [draft, setDraft] = useState<RuleDraft>(() => ({
    ...draftOf(rule),
    endpoint: rule?.endpoint ?? endpoints[0] ?? '',
  }));
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const [touched, setTouched] = useState(false);
  const invalid = validateDraft(draft);
  const kindLabel = (k: string) =>
    k === 'main'
      ? t('routing.kind_main')
      : k === 'compaction'
        ? t('routing.kind_compaction')
        : k === 'summary'
          ? t('routing.kind_summary')
          : t('routing.kind_title');
  const set = (patch: Partial<RuleDraft>) => setDraft((d) => ({ ...d, ...patch }));
  const endpointOptions: Array<[string, string]> = endpoints.map((e) => [e, e]);
  if (draft.endpoint && !endpoints.includes(draft.endpoint))
    endpointOptions.push([draft.endpoint, t('routing.unknownEndpoint', { name: draft.endpoint })]);

  const submit = async () => {
    setTouched(true);
    if (invalid) return;
    setBusy(true);
    setError(null);
    try {
      await onSubmit(makeRule(draft));
    } catch (e) {
      setError(e);
      setBusy(false);
    }
  };

  return (
    <FormModal
      id="routing-rule-form"
      title={rule ? t('routing.editRule') : t('routing.addRule')}
      busy={busy}
      error={error}
      onSubmit={submit}
      onClose={onClose}
    >
      <TextField
        id="rule-name"
        label={t('routing.fieldName')}
        hint={t('routing.fieldNameHint')}
        value={draft.name}
        onChange={(v) => set({ name: v })}
        autoFocus
      />
      <SelectField
        id="rule-endpoint"
        label={t('routing.colEndpoint')}
        error={touched && invalid === 'routing.errEndpoint' ? t(invalid) : undefined}
        value={draft.endpoint}
        onChange={(v) => set({ endpoint: v })}
        options={endpointOptions.length ? endpointOptions : [['', t('routing.noEndpoints')]]}
      />
      <SelectField
        id="rule-mode"
        label={t('routing.fieldMode')}
        value={draft.mode}
        onChange={(v) => set({ mode: v as RuleDraft['mode'] })}
        options={[
          ['', t('routing.any')],
          ['plan', t('routing.modePlan')],
          ['normal', t('routing.modeNormal')],
        ]}
      />
      <SelectField
        id="rule-kind"
        label={t('routing.fieldCallKind')}
        hint={t('routing.fieldCallKindHint')}
        value={draft.callKind}
        onChange={(v) => set({ callKind: v })}
        options={[['', t('routing.any')], ...CALL_KINDS.map((k): [string, string] => [k, kindLabel(k)])]}
      />
      <TextField
        id="rule-subagent"
        label={t('routing.fieldSubagent')}
        hint={t('routing.fieldSubagentHint')}
        value={draft.subagent}
        onChange={(v) => set({ subagent: v })}
        mono
        error={touched && invalid === 'routing.errSubagent' ? t(invalid) : undefined}
      />
      <NumberField
        id="rule-context"
        label={t('routing.fieldContext')}
        value={draft.contextAbovePercent}
        onChange={(v) => set({ contextAbovePercent: v })}
        min={1}
        max={100}
        step={1}
      />
      <NumberField
        id="rule-spend"
        label={t('routing.fieldSpend')}
        value={draft.spendTodayAboveUsd}
        onChange={(v) => set({ spendTodayAboveUsd: v })}
        min={0}
        step="any"
      />
    </FormModal>
  );
}

function ProfileModal({
  name,
  profiles,
  onClose,
  onSubmit,
}: {
  name: string | null;
  profiles: RoutingProfile[];
  onClose: () => void;
  onSubmit: (name: string, description: string) => Promise<void>;
}) {
  const { t } = useTranslation();
  const existing = profiles.find((p) => p.name === name) ?? null;
  const [value, setValue] = useState(name ?? '');
  const [description, setDescription] = useState(existing?.description ?? '');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const [touched, setTouched] = useState(false);
  const invalid = validateProfileName(value, profiles, name ?? undefined);

  const submit = async () => {
    setTouched(true);
    if (invalid) return;
    setBusy(true);
    try {
      await onSubmit(value.trim(), description.trim());
    } catch (e) {
      setError(e);
      setBusy(false);
    }
  };

  return (
    <FormModal
      id="routing-profile-form"
      title={name ? t('routing.renameProfile') : t('routing.addProfile')}
      busy={busy}
      error={error}
      onSubmit={submit}
      onClose={onClose}
    >
      <TextField
        id="profile-name"
        label={t('routing.fieldProfileName')}
        value={value}
        onChange={setValue}
        autoFocus
        error={touched && invalid ? t(invalid) : undefined}
      />
      <TextField
        id="profile-description"
        label={t('routing.fieldDescription')}
        value={description}
        onChange={setDescription}
      />
    </FormModal>
  );
}

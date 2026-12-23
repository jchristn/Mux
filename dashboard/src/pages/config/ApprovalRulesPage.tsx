import { useCallback, useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { mux, type ApprovalRuleDto, type ApprovalRulesDto } from '../../api';
import type { MenuItem } from '../../components/ActionMenu';
import { StatePill } from '../../components/Badges';
import { Banner } from '../../components/Banner';
import { ConfirmModal } from '../../components/ConfirmModal';
import { DataTable, type Column } from '../../components/DataTable';
import { SelectField, TextField } from '../../components/Fields';
import { FormModal } from '../../components/FormModal';
import { PageHeader } from '../../components/PageHeader';
import { usePageTitle } from '../../context/PageTitleContext';
import { useToast } from '../../context/ToastContext';
import { useLiveReload } from '../../hooks/useLiveReload';
import { choiceOf, makeRule, moveRule, putRule, removeRule, toWire, validateDraft, type RuleChoice } from './approvalRulesModel';

interface Row {
  index: number;
  rule: ApprovalRuleDto;
}

type Dialog = { mode: 'edit'; index: number | null } | { mode: 'delete'; index: number };

/**
 * Approval rules: the user's ordered rules (`approvalRules` in settings.json) that allow, ask, or deny tool calls by
 * tool and pattern, editable here and saved at once, plus the project's rules from `.mux/settings.json`, read-only.
 * The same rules the terminal `/permissions` view and the desktop Permissions window edit.
 */
export function ApprovalRulesPage() {
  const { t } = useTranslation();
  const toast = useToast();
  usePageTitle(t('approvalRules.title'));
  const [data, setData] = useState<ApprovalRulesDto | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<unknown>(null);
  const [dialog, setDialog] = useState<Dialog | null>(null);

  const load = useCallback(async () => {
    setLoading(true);
    try {
      setData(await mux.settings.getApprovalRules());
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
  useLiveReload(['settings'], () => void load());

  const rules = data?.rules ?? [];
  const save = async (next: ApprovalRuleDto[]) => {
    const saved = await mux.settings.putApprovalRules({ rules: toWire(next) });
    setData((current) => (current ? { ...current, rules: saved.rules } : saved));
    toast.success(t('approvalRules.saved'));
  };
  const saveOrToast = (next: ApprovalRuleDto[]) => save(next).catch((e) => toast.error(e));

  const actionCell = (rule: ApprovalRuleDto) => {
    const choice = choiceOf(rule);
    const tone = choice === 'allow' ? 'success' : choice === 'ask' ? 'accent' : 'danger';
    const label = choice === 'allow' ? t('approvalRules.action_allow') : choice === 'ask' ? t('approvalRules.action_ask') : choice === 'deny' ? t('approvalRules.action_deny') : t('approvalRules.action_harddeny');
    return <StatePill tone={tone} label={label} />;
  };

  const columns: Column<Row>[] = [
    { id: 'n', header: '#', className: 'num', mobile: 'meta', render: (r) => String(r.index + 1) },
    { id: 'action', header: t('approvalRules.colAction'), mobile: 'badge', render: (r) => actionCell(r.rule) },
    { id: 'tool', header: t('approvalRules.colTool'), pinned: true, mobile: 'title', className: 'mono', render: (r) => r.rule.tool },
    { id: 'pattern', header: t('approvalRules.colPattern'), className: 'mono', render: (r) => r.rule.pattern ?? <span className="muted small">{t('approvalRules.anyCall')}</span> },
    { id: 'description', header: t('approvalRules.colDescription'), hideBelow: 'lg', render: (r) => r.rule.description ?? '' },
  ];

  const projectColumns: Column<Row>[] = [
    ...columns,
    { id: 'applied', header: t('approvalRules.colApplied'), render: (r) => (r.rule.applied ? null : <StatePill tone="warning" label={t('approvalRules.skipped')} />) },
  ];

  const actions = (r: Row): MenuItem[] => [
    { label: t('common.edit'), icon: 'edit', onSelect: () => setDialog({ mode: 'edit', index: r.index }) },
    { label: t('approvalRules.moveUp'), icon: 'chevronUp', disabled: r.index === 0, onSelect: () => void saveOrToast(moveRule(rules, r.index, r.index - 1)) },
    { label: t('approvalRules.moveDown'), icon: 'chevronDown', disabled: r.index === rules.length - 1, onSelect: () => void saveOrToast(moveRule(rules, r.index, r.index + 1)) },
    { label: t('common.delete'), icon: 'trash', danger: true, separatorBefore: true, onSelect: () => setDialog({ mode: 'delete', index: r.index }) },
  ];

  const rows = rules.map((rule, index) => ({ index, rule }));
  const projectRows = (data?.projectRules ?? []).map((rule, index) => ({ index, rule }));

  return (
    <div className="page">
      <PageHeader title={t('approvalRules.title')} subtitle={t('approvalRules.subtitle')} />
      {(data?.warnings ?? []).map((w) => (
        <Banner key={w} tone="warning">
          {w}
        </Banner>
      ))}
      <DataTable
        tableId="approval-rules"
        caption={t('approvalRules.title')}
        columns={columns}
        rows={rows}
        rowKey={(r) => String(r.index)}
        loading={loading}
        error={error}
        onRetry={load}
        onRefresh={load}
        onRowClick={(r) => setDialog({ mode: 'edit', index: r.index })}
        rowActions={actions}
        addLabel={t('approvalRules.add')}
        onAdd={() => setDialog({ mode: 'edit', index: null })}
        empty={t('approvalRules.empty')}
      />
      <h2 className="section-title">{t('approvalRules.projectTitle')}</h2>
      <p className="muted small" data-testid="approval-rules-project">
        {data?.projectFile
          ? t('approvalRules.projectFile', { file: data.projectFile, trust: data.projectTrusted ? t('approvalRules.trusted') : t('approvalRules.untrusted') })
          : t('approvalRules.projectNone')}
      </p>
      {projectRows.length ? <DataTable tableId="approval-rules-project" caption={t('approvalRules.projectTitle')} columns={projectColumns} rows={projectRows} rowKey={(r) => String(r.index)} /> : null}
      {dialog?.mode === 'edit' ? (
        <RuleModal
          rule={dialog.index === null ? null : (rules[dialog.index] ?? null)}
          onClose={() => setDialog(null)}
          onSubmit={async (rule) => {
            await save(putRule(rules, dialog.index, rule));
            setDialog(null);
          }}
        />
      ) : null}
      {dialog?.mode === 'delete' ? (
        <ConfirmModal
          title={t('approvalRules.deleteTitle', { n: dialog.index + 1 })}
          body={t('approvalRules.deleteBody')}
          confirmLabel={t('common.delete')}
          danger
          onClose={() => setDialog(null)}
          onConfirm={() => save(removeRule(rules, dialog.index))}
        />
      ) : null}
    </div>
  );
}

function RuleModal({ rule, onClose, onSubmit }: { rule: ApprovalRuleDto | null; onClose: () => void; onSubmit: (rule: ApprovalRuleDto) => Promise<void> }) {
  const { t } = useTranslation();
  const [choice, setChoice] = useState<RuleChoice>(rule ? choiceOf(rule) : 'allow');
  const [tool, setTool] = useState(rule?.tool ?? '');
  const [pattern, setPattern] = useState(rule?.pattern ?? '');
  const [description, setDescription] = useState(rule?.description ?? '');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const invalid = validateDraft(tool, pattern, description);
  const [touched, setTouched] = useState(false);

  const submit = async () => {
    setTouched(true);
    if (invalid) return;
    setBusy(true);
    setError(null);
    try {
      await onSubmit(makeRule(choice, tool, pattern, description));
    } catch (e) {
      setError(e);
      setBusy(false);
    }
  };

  return (
    <FormModal id="approval-rule-form" title={rule ? t('approvalRules.editTitle') : t('approvalRules.addTitle')} busy={busy} error={error} onSubmit={submit} onClose={onClose}>
      <SelectField
        id="rule-action"
        label={t('approvalRules.colAction')}
        hint={t('approvalRules.actionHint')}
        value={choice}
        onChange={(v) => setChoice(v as RuleChoice)}
        options={[
          ['allow', t('approvalRules.action_allow')],
          ['ask', t('approvalRules.action_ask')],
          ['deny', t('approvalRules.action_deny')],
          ['hard-deny', t('approvalRules.action_harddeny')],
        ]}
      />
      <TextField id="rule-tool" label={t('approvalRules.colTool')} hint={t('approvalRules.toolHint')} value={tool} onChange={setTool} mono autoFocus error={touched && invalid === 'approvalRules.errTool' ? t(invalid) : undefined} />
      <TextField id="rule-pattern" label={t('approvalRules.colPattern')} hint={t('approvalRules.patternHint')} value={pattern} onChange={setPattern} mono error={touched && invalid && invalid !== 'approvalRules.errTool' && invalid !== 'approvalRules.errDescription' ? t(invalid) : undefined} />
      <TextField id="rule-description" label={t('approvalRules.colDescription')} value={description} onChange={setDescription} error={touched && invalid === 'approvalRules.errDescription' ? t(invalid) : undefined} />
    </FormModal>
  );
}

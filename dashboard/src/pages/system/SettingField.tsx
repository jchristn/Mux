import { useTranslation } from 'react-i18next';
import type { SettingsFieldInfo } from '../../api';
import { StatePill } from '../../components/Badges';
import { PasswordInput } from '../../components/PasswordInput';
import { labelKey, type DraftValue, type FieldProblem } from '../../lib/settingsForm';
import { hintKey, secretIsSet } from './settingsModel';

interface SettingFieldProps {
  field: SettingsFieldInfo;
  value: DraftValue;
  problem?: FieldProblem;
  disabled: boolean;
  onChange: (value: DraftValue) => void;
}

/** One setting as a labeled control chosen from its metadata, with live or restart, secret, and environment state. */
export function SettingField({ field, value, problem, disabled, onChange }: SettingFieldProps) {
  const { t } = useTranslation();
  const id = 'setting-' + field.path.replace(/\./g, '-');
  const locked = disabled || field.envOverridden;
  const label = t(labelKey(field.path), { defaultValue: field.path });
  const describedBy = id + '-hint' + (problem ? ' ' + id + '-error' : '');
  const common = {
    id,
    disabled: locked,
    'aria-invalid': problem ? true : undefined,
    'aria-describedby': describedBy,
  };
  const text = typeof value === 'string' ? value : '';

  let control = null;
  if (field.type === 'boolean') {
    // The checkbox carries the label, so it sits in the label row with the pills.
  } else if (field.type === 'enum') {
    control = (
      <select {...common} className="select" value={text} onChange={(e) => onChange(e.target.value)}>
        {(field.allowedValues ?? []).map((v) => (
          <option key={v} value={v}>
            {t('settings.values.' + v, { defaultValue: v })}
          </option>
        ))}
      </select>
    );
  } else if (field.type === 'stringList') {
    control = (
      <textarea
        {...common}
        className="textarea mono"
        rows={3}
        spellCheck={false}
        value={text}
        onChange={(e) => onChange(e.target.value)}
      />
    );
  } else if (field.secret) {
    control = (
      <PasswordInput
        {...common}
        autoComplete="new-password"
        spellCheck={false}
        placeholder={secretIsSet(field) ? t('settings.secretKeep') : t('settings.secretNotSet')}
        value={text}
        onChange={(e) => onChange(e.target.value)}
      />
    );
  } else {
    const numeric = field.type === 'integer' || field.type === 'number';
    control = (
      <input
        {...common}
        className={'input' + (numeric || field.format === 'url' || field.format === 'hostname' ? ' mono' : '')}
        type={numeric ? 'number' : 'text'}
        inputMode={field.type === 'integer' ? 'numeric' : field.type === 'number' ? 'decimal' : undefined}
        step={field.type === 'number' ? 'any' : undefined}
        min={field.minimum ?? undefined}
        max={field.maximum ?? undefined}
        autoComplete="off"
        spellCheck={false}
        value={text}
        onChange={(e) => onChange(e.target.value)}
      />
    );
  }

  const notes: string[] = [];
  if ((field.type === 'integer' || field.type === 'number') && field.minimum != null && field.maximum != null)
    notes.push(t('settings.range', { min: field.minimum, max: field.maximum }));
  if (field.type === 'stringList') notes.push(t('settings.listHint'));
  if (
    !field.secret &&
    field.default !== undefined &&
    field.default !== null &&
    field.default !== '' &&
    field.type !== 'stringList'
  ) {
    const shown =
      field.type === 'boolean'
        ? field.default === true
          ? t('common.yes')
          : t('common.no')
        : field.type === 'enum'
          ? t('settings.values.' + String(field.default), { defaultValue: String(field.default) })
          : String(field.default);
    notes.push(t('settings.defaultValue', { value: shown }));
  }

  return (
    <div className="field setting-field" data-setting={field.path}>
      <span className="field-label setting-label">
        {field.type === 'boolean' ? (
          <label className="checkbox">
            <input {...common} type="checkbox" checked={value === true} onChange={(e) => onChange(e.target.checked)} />
            <span>{label}</span>
          </label>
        ) : (
          <label htmlFor={id}>{label}</label>
        )}
        {field.applyMode === 'live' ? (
          <StatePill tone="success" label={t('settings.live')} title={t('settings.liveHint')} />
        ) : (
          <StatePill tone="neutral" label={t('settings.restartRequired')} title={t('settings.restartRequiredHint')} />
        )}
        {field.secret ? (
          <StatePill
            tone={secretIsSet(field) ? 'accent' : 'neutral'}
            label={secretIsSet(field) ? t('common.set') : t('common.notSet')}
          />
        ) : null}
        {field.envOverridden ? <StatePill tone="info" label={t('settings.envOverridden')} /> : null}
        {field.pendingRestart ? <StatePill tone="warning" label={t('settings.pendingRestart')} /> : null}
      </span>
      {control}
      {problem ? (
        <span id={id + '-error'} className="field-error" role="alert">
          {t('settings.fieldErrors.' + problem.key, problem.values ?? {})}
        </span>
      ) : null}
      <span id={id + '-hint'} className="field-hint">
        {t(hintKey(field.path), { defaultValue: field.description })}
        {field.envOverridden && field.environmentVariable ? (
          <> {t('settings.envHint', { name: field.environmentVariable })}</>
        ) : null}
        <span className="setting-meta">
          <span className="mono">{field.path}</span>
          {notes.map((note) => (
            <span key={note}>{note}</span>
          ))}
        </span>
      </span>
    </div>
  );
}

import type { ReactNode } from 'react';
import { FormField } from './FormField';
import { PasswordInput } from './PasswordInput';

interface Base {
  id: string;
  label: string;
  hint?: string;
  error?: string | null;
  disabled?: boolean;
}

/** A labeled single-line text input. */
export function TextField({
  id,
  label,
  hint,
  error,
  disabled,
  value,
  onChange,
  placeholder,
  mono,
  autoFocus,
}: Base & {
  value: string;
  onChange: (value: string) => void;
  placeholder?: string;
  mono?: boolean;
  autoFocus?: boolean;
}) {
  return (
    <FormField id={id} label={label} hint={hint} error={error}>
      <input
        id={id}
        className={'input' + (mono ? ' mono' : '')}
        value={value}
        placeholder={placeholder}
        disabled={disabled}
        aria-invalid={!!error}
        aria-describedby={id + '-msg'}
        data-autofocus={autoFocus ? true : undefined}
        spellCheck={mono ? false : undefined}
        onChange={(e) => onChange(e.target.value)}
      />
    </FormField>
  );
}

/** A labeled number input; empty reads as null. `min` and `max` clamp nothing, the server validates. */
export function NumberField({
  id,
  label,
  hint,
  error,
  disabled,
  value,
  onChange,
  min,
  max,
  step,
  placeholder,
}: Base & {
  value: number | null | undefined;
  onChange: (value: number | null) => void;
  min?: number;
  max?: number;
  step?: number | 'any';
  placeholder?: string;
}) {
  return (
    <FormField id={id} label={label} hint={hint} error={error}>
      <input
        id={id}
        type="number"
        className="input"
        value={value === null || value === undefined ? '' : value}
        min={min}
        max={max}
        step={step}
        placeholder={placeholder}
        disabled={disabled}
        aria-invalid={!!error}
        aria-describedby={id + '-msg'}
        onChange={(e) => onChange(e.target.value === '' ? null : Number(e.target.value))}
      />
    </FormField>
  );
}

/** A labeled select over a bounded set; `options` are [value, label] pairs. */
export function SelectField({
  id,
  label,
  hint,
  error,
  disabled,
  value,
  onChange,
  options,
}: Base & { value: string; onChange: (value: string) => void; options: Array<[string, string]> }) {
  return (
    <FormField id={id} label={label} hint={hint} error={error}>
      <select
        id={id}
        className="select"
        value={value}
        disabled={disabled}
        aria-describedby={id + '-msg'}
        onChange={(e) => onChange(e.target.value)}
      >
        {options.map(([v, text]) => (
          <option key={v} value={v}>
            {text}
          </option>
        ))}
      </select>
    </FormField>
  );
}

/** A checkbox with its label and an optional hint underneath. */
export function CheckboxField({
  id,
  label,
  hint,
  disabled,
  checked,
  onChange,
}: Omit<Base, 'error'> & { checked: boolean; onChange: (checked: boolean) => void }) {
  return (
    <div className="field">
      <label className="checkbox" htmlFor={id}>
        <input id={id} type="checkbox" checked={checked} disabled={disabled} onChange={(e) => onChange(e.target.checked)} />
        <span>{label}</span>
      </label>
      {hint ? <span className="field-hint">{hint}</span> : null}
    </div>
  );
}

/** A multi-line text area; `mono` for prompts, commands, and code. */
export function TextAreaField({
  id,
  label,
  hint,
  error,
  disabled,
  value,
  onChange,
  rows = 6,
  mono,
  placeholder,
}: Base & {
  value: string;
  onChange: (value: string) => void;
  rows?: number;
  mono?: boolean;
  placeholder?: string;
}) {
  return (
    <FormField id={id} label={label} hint={hint} error={error}>
      <textarea
        id={id}
        className={'textarea' + (mono ? ' mono' : '')}
        rows={rows}
        value={value}
        placeholder={placeholder}
        disabled={disabled}
        aria-invalid={!!error}
        aria-describedby={id + '-msg'}
        spellCheck={mono ? false : undefined}
        onChange={(e) => onChange(e.target.value)}
      />
    </FormField>
  );
}

/** A list of strings edited one per line (arguments, environment entries, allowed tools). */
export function LinesField(props: Base & { value: string[]; onChange: (value: string[]) => void; rows?: number }) {
  const { value, onChange, ...rest } = props;
  return (
    <TextAreaField
      {...rest}
      mono
      rows={props.rows ?? 3}
      value={value.join('\n')}
      onChange={(text) => onChange(text.split('\n').map((line) => line.trimEnd()).filter((line, i, all) => line || i < all.length - 1))}
    />
  );
}

/** A secret input: shows whether a value is stored, and sends one only when the user types a new value. */
export function SecretField({
  id,
  label,
  hint,
  error,
  disabled,
  value,
  onChange,
  isSet,
  setText,
  notSetText,
}: Base & {
  value: string;
  onChange: (value: string) => void;
  isSet: boolean;
  setText: string;
  notSetText: string;
}) {
  return (
    <FormField id={id} label={label} hint={hint} error={error}>
      <PasswordInput
        id={id}
        value={value}
        disabled={disabled}
        autoComplete="new-password"
        spellCheck={false}
        placeholder={isSet ? setText : notSetText}
        aria-describedby={id + '-msg'}
        onChange={(e) => onChange(e.target.value)}
      />
    </FormField>
  );
}

/** A titled group of fields inside a form. */
export function FieldSection({ title, children }: { title: string; children: ReactNode }) {
  return (
    <fieldset className="plain-fieldset form-section">
      <legend className="section-title">{title}</legend>
      <div className="form-grid form-grid-2">{children}</div>
    </fieldset>
  );
}

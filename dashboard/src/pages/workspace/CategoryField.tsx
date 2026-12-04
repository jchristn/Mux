import { FormField } from '../../components/FormField';

/** A text input that suggests the known skill categories (a datalist), and still takes a new one. */
export function CategoryField({
  id,
  label,
  hint,
  value,
  onChange,
  placeholder,
  categories,
  autoFocus,
}: {
  id: string;
  label: string;
  hint?: string;
  value: string;
  onChange: (value: string) => void;
  placeholder?: string;
  categories: string[];
  autoFocus?: boolean;
}) {
  return (
    <FormField id={id} label={label} hint={hint}>
      <input
        id={id}
        className="input mono"
        list={id + '-list'}
        value={value}
        placeholder={placeholder}
        aria-describedby={id + '-msg'}
        data-autofocus={autoFocus ? true : undefined}
        spellCheck={false}
        onChange={(e) => onChange(e.target.value)}
      />
      <datalist id={id + '-list'}>
        {categories.map((c) => (
          <option key={c} value={c} />
        ))}
      </datalist>
    </FormField>
  );
}

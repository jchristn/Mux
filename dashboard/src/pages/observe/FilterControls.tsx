import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import type { TableQuery } from '../../hooks/useTableQuery';
import { toLocalInput } from './filterModel';

/** A labeled filter field in a table's filter row. */
export function FilterField({
  id,
  label,
  children,
  wide,
}: {
  id: string;
  label: string;
  children: ReactNode;
  wide?: boolean;
}) {
  return (
    <div className="field filter-field" style={wide ? { minWidth: 200 } : undefined}>
      <label htmlFor={id}>{label}</label>
      {children}
    </div>
  );
}

/** A text filter bound to a URL filter. */
export function TextFilter({
  table,
  name,
  id,
  label,
  placeholder,
  mono,
  numeric,
}: {
  table: TableQuery;
  name: string;
  id: string;
  label: string;
  placeholder?: string;
  mono?: boolean;
  numeric?: boolean;
}) {
  return (
    <FilterField id={id} label={label}>
      <input
        id={id}
        className={'input' + (mono ? ' mono' : '')}
        inputMode={numeric ? 'numeric' : undefined}
        placeholder={placeholder}
        spellCheck={false}
        value={table.filters[name] ?? ''}
        onChange={(e) => table.setFilter(name, e.target.value)}
      />
    </FilterField>
  );
}

/** A select filter bound to a URL filter; the first option is "Any". */
export function SelectFilter({
  table,
  name,
  id,
  label,
  options,
}: {
  table: TableQuery;
  name: string;
  id: string;
  label: string;
  options: Array<[string, string]>;
}) {
  const { t } = useTranslation();
  return (
    <FilterField id={id} label={label}>
      <select
        id={id}
        className="select"
        value={table.filters[name] ?? ''}
        onChange={(e) => table.setFilter(name, e.target.value)}
      >
        <option value="">{t('common.any')}</option>
        {options.map(([value, text]) => (
          <option key={value} value={value}>
            {text}
          </option>
        ))}
      </select>
    </FilterField>
  );
}

/** A yes/no filter (`true`, `false`, or unset). */
export function BoolFilter({ table, name, id, label }: { table: TableQuery; name: string; id: string; label: string }) {
  const { t } = useTranslation();
  return (
    <SelectFilter
      table={table}
      name={name}
      id={id}
      label={label}
      options={[
        ['true', t('common.yes')],
        ['false', t('common.no')],
      ]}
    />
  );
}

/** From and to inputs (local time) for the `fromUtc` and `toUtc` URL filters; links may carry ISO UTC. */
export function TimeFilters({ table, idPrefix }: { table: TableQuery; idPrefix: string }) {
  const { t } = useTranslation();
  return (
    <>
      <FilterField id={idPrefix + '-from'} label={t('requests.from')}>
        <input
          id={idPrefix + '-from'}
          className="input"
          type="datetime-local"
          value={toLocalInput(table.filters.fromUtc)}
          onChange={(e) => table.setFilter('fromUtc', e.target.value)}
        />
      </FilterField>
      <FilterField id={idPrefix + '-to'} label={t('requests.to')}>
        <input
          id={idPrefix + '-to'}
          className="input"
          type="datetime-local"
          value={toLocalInput(table.filters.toUtc)}
          onChange={(e) => table.setFilter('toUtc', e.target.value)}
        />
      </FilterField>
    </>
  );
}

/** The "Clear filters" button at the end of a filter row. */
export function ClearFilters({ table }: { table: TableQuery }) {
  const { t } = useTranslation();
  return (
    <button type="button" className="btn btn-sm filter-clear" onClick={table.clearFilters} disabled={!table.filtered}>
      {t('common.clear')}
    </button>
  );
}

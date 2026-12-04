import { useCallback, useState } from 'react';
import { useTranslation } from 'react-i18next';
import type { MenuItem } from '../components/ActionMenu';

/** Which record dialog is open. `create` with a record is a duplicate (pre-filled, saved as new). */
export type RecordMode = 'view' | 'edit' | 'create' | 'json' | 'delete';

export interface RecordModalState<T> {
  mode: RecordMode | null;
  record: T | null;
  open: (mode: RecordMode, record?: T | null) => void;
  close: () => void;
  /** The standard row menu: View, Edit, View JSON, Duplicate, then extras, then Delete. */
  actions: (record: T, options?: RowActionOptions) => MenuItem[];
}

export interface RowActionOptions {
  /** Hide Edit and Delete (built-in or read-only records). */
  readOnly?: boolean;
  /** Hide Duplicate (records where a copy makes no sense). */
  noDuplicate?: boolean;
  /** Hide Delete only. */
  noDelete?: boolean;
  /** Product-specific actions placed before Delete. */
  extra?: MenuItem[];
}

/** Dialog state and the standard row actions for a record page (DASHBOARD_STYLE_AND_USABILITY.md "Row Actions"). */
export function useRecordModals<T>(): RecordModalState<T> {
  const { t } = useTranslation();
  const [mode, setMode] = useState<RecordMode | null>(null);
  const [record, setRecord] = useState<T | null>(null);
  const open = useCallback((next: RecordMode, value: T | null = null) => {
    setRecord(value);
    setMode(next);
  }, []);
  const close = useCallback(() => {
    setMode(null);
    setRecord(null);
  }, []);
  const actions = useCallback(
    (row: T, options: RowActionOptions = {}): MenuItem[] => {
      const items: MenuItem[] = [{ label: t('common.view'), icon: 'eye', onSelect: () => open('view', row) }];
      if (!options.readOnly) items.push({ label: t('common.edit'), icon: 'edit', onSelect: () => open('edit', row) });
      items.push({ label: t('common.viewJson'), icon: 'braces', onSelect: () => open('json', row) });
      if (!options.noDuplicate)
        items.push({ label: t('common.duplicate'), icon: 'copyPlus', onSelect: () => open('create', row) });
      items.push(...(options.extra ?? []));
      if (!options.readOnly && !options.noDelete)
        items.push({
          label: t('common.delete'),
          icon: 'trash',
          danger: true,
          separatorBefore: true,
          onSelect: () => open('delete', row),
        });
      return items;
    },
    [open, t],
  );
  return { mode, record, open, close, actions };
}

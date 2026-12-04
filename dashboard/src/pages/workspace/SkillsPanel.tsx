import { useCallback, useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { mux, type SkillCategoryCount, type SkillDto } from '../../api';
import { StatePill } from '../../components/Badges';
import { ConfirmModal } from '../../components/ConfirmModal';
import { DataTable, EmptyState, type Column } from '../../components/DataTable';
import { Icon } from '../../components/Icon';
import { JsonViewerModal } from '../../components/JsonViewerModal';
import { useToast } from '../../context/ToastContext';
import { useLiveReload } from '../../hooks/useLiveReload';
import { useRecordModals } from '../../hooks/useRecordModals';
import { useServerTable } from '../../hooks/useServerTable';
import { useLocale } from '../../i18n/runtime';
import { formatNumber } from '../../lib/format';
import { SkillCategoryModal } from './SkillCategoryModal';
import { SkillFormModal } from './SkillFormModal';
import { SkillViewModal } from './SkillViewModal';

/** The skills table: filter by category and state, enable or disable, recategorize, write, and delete skills. */
export function SkillsPanel() {
  const { t } = useTranslation();
  const locale = useLocale();
  const toast = useToast();
  const list = useServerTable<SkillDto>('skills', ['q', 'category', 'enabled'], (query) => mux.skills.listSkills(query));
  const modal = useRecordModals<SkillDto>();
  const [categories, setCategories] = useState<SkillCategoryCount[]>([]);
  const [categoryFor, setCategoryFor] = useState<SkillDto | null>(null);
  const { reload } = list;

  const loadCategories = useCallback(() => {
    mux.skills.listSkillCategories({ pageSize: 1000, sortBy: 'category' }).then(
      (page) => setCategories(page.items),
      () => setCategories([]),
    );
  }, []);
  useEffect(loadCategories, [loadCategories]);
  const refresh = useCallback(() => {
    void reload();
    loadCategories();
  }, [reload, loadCategories]);
  useLiveReload(['skills'], refresh);

  const toggle = async (s: SkillDto) => {
    try {
      await mux.skills.setSkillEnabled(s.id, { enabled: !s.enabled });
      toast.success(s.enabled ? t('skills.disabledToast', { name: s.id }) : t('skills.enabledToast', { name: s.id }));
      void reload();
    } catch (err) {
      toast.error(err);
    }
  };

  const columns: Column<SkillDto>[] = [
    {
      id: 'name',
      header: t('skills.colName'),
      pinned: true,
      sortKey: 'id',
      render: (s) => (
        <span className="cell-stack">
          <span className="cell-title mono">{s.id}</span>
          {s.title && s.title !== s.id ? <span className="muted small">{s.title}</span> : null}
        </span>
      ),
    },
    {
      id: 'category',
      header: t('skills.colCategory'),
      sortKey: 'category',
      render: (s) => (
        <span className="chip" title={s.categoryOverridden ? t('skills.categoryOverridden') : undefined}>
          {s.category + (s.categoryOverridden ? ' *' : '')}
        </span>
      ),
    },
    { id: 'description', header: t('skills.colDescription'), render: (s) => <span className="ws-clamp">{s.description}</span> },
    { id: 'commands', header: t('skills.colCommands'), className: 'num', render: (s) => formatNumber(locale, s.commands) },
    {
      id: 'state',
      header: t('skills.colState'),
      render: (s) => (
        <span className="chips">
          <StatePill tone={s.enabled ? 'success' : 'neutral'} label={s.enabled ? t('common.enabled') : t('common.disabled')} />
          {!s.valid ? <StatePill tone="danger" label={t('skills.invalid')} title={s.errors.join('\n')} /> : null}
        </span>
      ),
    },
    {
      id: 'mutating',
      header: t('skills.colMutating'),
      defaultHidden: true,
      render: (s) => (s.mutating ? <StatePill tone="warning" label={t('skills.mutating')} title={t('skills.mutatingHint')} /> : null),
    },
  ];

  const add = (
    <button type="button" className="btn btn-primary" onClick={() => modal.open('create')}>
      <Icon name="plus" size={16} />
      {t('skills.add')}
    </button>
  );

  return (
    <>
      <DataTable
        tableId="skills"
        columns={columns}
        rows={list.data?.items ?? []}
        rowKey={(s) => s.id}
        loading={list.loading}
        error={list.error}
        onRetry={list.reload}
        onRefresh={refresh}
        paging={list.paging}
        addLabel={t('skills.add')}
        onAdd={() => modal.open('create')}
        onRowClick={(s) => modal.open('view', s)}
        rowActions={(s) =>
          modal.actions(s, {
            extra: [
              {
                label: s.enabled ? t('skills.disable') : t('skills.enable'),
                icon: s.enabled ? 'x' : 'check',
                onSelect: () => void toggle(s),
              },
              { label: t('skills.setCategory'), icon: 'tag', onSelect: () => setCategoryFor(s) },
            ],
          })
        }
        filters={
          <>
            <input
              className="input"
              type="search"
              aria-label={t('common.filterLabel')}
              placeholder={t('common.filterPlaceholder')}
              value={list.table.filters.q}
              onChange={(e) => list.table.setFilter('q', e.target.value)}
            />
            <select
              className="select select-sm"
              aria-label={t('skills.colCategory')}
              value={list.table.filters.category}
              onChange={(e) => list.table.setFilter('category', e.target.value)}
            >
              <option value="">{t('skills.allCategories')}</option>
              {categories.map((c) => (
                <option key={c.category} value={c.category}>
                  {t('skills.categoryOption', { category: c.category, count: c.count })}
                </option>
              ))}
            </select>
            <select
              className="select select-sm"
              aria-label={t('skills.colState')}
              value={list.table.filters.enabled}
              onChange={(e) => list.table.setFilter('enabled', e.target.value)}
            >
              <option value="">{t('skills.allStates')}</option>
              <option value="true">{t('common.enabled')}</option>
              <option value="false">{t('common.disabled')}</option>
            </select>
          </>
        }
        empty={list.table.filtered ? t('table.noMatches') : <EmptyState icon="tool" title={t('skills.empty')} body={t('skills.emptyBody')} action={add} />}
      />

      {modal.mode === 'create' || modal.mode === 'edit' ? (
        <SkillFormModal
          source={modal.record}
          mode={modal.mode}
          categories={categories.map((c) => c.category)}
          onClose={modal.close}
          onSaved={() => {
            modal.close();
            refresh();
          }}
        />
      ) : null}
      {modal.mode === 'view' && modal.record ? (
        <SkillViewModal skill={modal.record} onClose={modal.close} onEdit={() => modal.open('edit', modal.record)} />
      ) : null}
      {modal.mode === 'json' && modal.record ? (
        <JsonViewerModal title={modal.record.id} value={modal.record} onClose={modal.close} />
      ) : null}
      {modal.mode === 'delete' && modal.record ? (
        <ConfirmModal
          title={t('confirm.deleteTitle', { name: modal.record.id })}
          body={t('skills.deleteBody', { name: modal.record.id })}
          confirmLabel={t('common.delete')}
          danger
          onClose={modal.close}
          onConfirm={async () => {
            await mux.skills.deleteSkill(modal.record!.id);
            toast.success(t('common.deleted'));
            refresh();
          }}
        />
      ) : null}
      {categoryFor ? (
        <SkillCategoryModal
          skill={categoryFor}
          categories={categories.map((c) => c.category)}
          onClose={() => setCategoryFor(null)}
          onSaved={() => {
            setCategoryFor(null);
            refresh();
          }}
        />
      ) : null}
    </>
  );
}

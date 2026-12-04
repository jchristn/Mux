import { useCallback, useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { mux, type PaletteActiveDto, type PaletteDto } from '../../api';
import { StatePill } from '../../components/Badges';
import { ConfirmModal } from '../../components/ConfirmModal';
import { CopyableId } from '../../components/CopyButton';
import { DataTable, type Column } from '../../components/DataTable';
import { DetailModal } from '../../components/DetailModal';
import { ErrorBanner } from '../../components/ErrorBanner';
import { JsonViewerModal } from '../../components/JsonViewerModal';
import { PageHeader } from '../../components/PageHeader';
import { usePageTitle } from '../../context/PageTitleContext';
import { useToast } from '../../context/ToastContext';
import { useLiveReload } from '../../hooks/useLiveReload';
import { useRecordModals } from '../../hooks/useRecordModals';
import { useServerTable } from '../../hooks/useServerTable';
import { PALETTE_ROLES, PREVIEW_ROLES, SYSTEM_PALETTE } from './paletteModel';

/** The color palettes the terminal, desktop app, and VS Code share: preview, choose the active one, remove custom ones. */
export function PalettesPage() {
  const { t } = useTranslation();
  const toast = useToast();
  usePageTitle(t('palettes.title'));
  const list = useServerTable<PaletteDto>('palettes', ['q'], (query) => mux.palettes.listPalettes(query));
  const modal = useRecordModals<PaletteDto>();
  const [active, setActive] = useState<PaletteActiveDto | null>(null);
  const [activeError, setActiveError] = useState<unknown>(null);
  const [all, setAll] = useState<PaletteDto[]>([]);
  const [busy, setBusy] = useState(false);

  const loadActive = useCallback(async () => {
    try {
      const [state, page] = await Promise.all([
        mux.palettes.getActivePalette(),
        mux.palettes.listPalettes({ pageSize: 100, sortBy: 'name' }),
      ]);
      setActive(state);
      setAll(page.items);
      setActiveError(null);
    } catch (e) {
      setActiveError(e);
    }
  }, []);

  useEffect(() => {
    void loadActive();
  }, [loadActive]);
  useLiveReload(['palettes', 'settings'], () => {
    void loadActive();
    void list.reload();
  });

  const current = active?.active ?? active?.defaultId ?? '';
  const choose = async (id: string) => {
    setBusy(true);
    try {
      setActive(await mux.palettes.setActivePalette({ id }));
      const name = id === SYSTEM_PALETTE ? t('palettes.system') : (all.find((p) => p.id === id)?.name ?? id);
      toast.success(t('palettes.activated', { name }));
    } catch (e) {
      toast.error(e);
    } finally {
      setBusy(false);
    }
  };

  const columns: Column<PaletteDto>[] = [
    {
      id: 'name',
      header: t('palettes.colName'),
      pinned: true,
      sortKey: 'name',
      render: (p) => (
        <span className="cell-title">
          {p.name}
          {p.id === current ? <StatePill tone="accent" label={t('palettes.active')} /> : null}
        </span>
      ),
    },
    { id: 'preview', header: t('palettes.colPreview'), render: (p) => <Swatches palette={p} /> },
    {
      id: 'mode',
      header: t('palettes.colMode'),
      hideBelow: 'lg',
      render: (p) => <StatePill tone="neutral" label={p.dark ? t('palettes.dark') : t('palettes.light')} />,
    },
    {
      id: 'kind',
      header: t('palettes.colKind'),
      hideBelow: 'lg',
      render: (p) => (p.builtIn ? t('palettes.builtIn') : t('palettes.custom')),
    },
    {
      id: 'id',
      header: t('palettes.colId'),
      sortKey: 'id',
      defaultHidden: true,
      render: (p) => <CopyableId value={p.id} />,
    },
  ];

  return (
    <div className="page">
      <PageHeader title={t('palettes.title')} subtitle={t('palettes.subtitle')} />
      {activeError ? <ErrorBanner error={activeError} onRetry={loadActive} /> : null}
      {active ? (
        <section className="panel palette-active" aria-labelledby="palette-active-title">
          <div>
            <h2 id="palette-active-title" className="section-title">
              {t('palettes.activeTitle')}
            </h2>
            <p className="muted small">{t('palettes.activeHint')}</p>
          </div>
          <div className="field">
            <label htmlFor="palette-active" className="sr-only">
              {t('palettes.activeTitle')}
            </label>
            <select
              id="palette-active"
              className="select"
              value={active.active ?? ''}
              disabled={busy}
              onChange={(e) => void choose(e.target.value)}
            >
              {!active.active ? (
                <option value="" disabled>
                  {t('palettes.defaultOption', {
                    name: all.find((p) => p.id === active.defaultId)?.name ?? active.defaultId,
                  })}
                </option>
              ) : null}
              <option value={SYSTEM_PALETTE}>{t('palettes.system')}</option>
              {all.map((p) => (
                <option key={p.id} value={p.id}>
                  {p.name}
                </option>
              ))}
            </select>
          </div>
        </section>
      ) : null}
      <DataTable
        tableId="palettes"
        columns={columns}
        rows={list.data?.items ?? []}
        rowKey={(p) => p.id}
        loading={list.loading}
        error={list.error}
        onRetry={list.reload}
        onRefresh={list.reload}
        paging={list.paging}
        onRowClick={(p) => modal.open('view', p)}
        rowActions={(p) => [
          ...modal.actions(p, { readOnly: true, noDuplicate: true }),
          {
            label: t('palettes.makeActive'),
            icon: 'check',
            disabled: busy || p.id === current,
            onSelect: () => void choose(p.id),
          },
          ...(p.builtIn
            ? []
            : [
                {
                  label: t('common.delete'),
                  icon: 'trash',
                  danger: true,
                  separatorBefore: true,
                  onSelect: () => modal.open('delete', p),
                },
              ]),
        ]}
        filters={
          <input
            className="input"
            type="search"
            aria-label={t('common.filterLabel')}
            placeholder={t('common.filterPlaceholder')}
            value={list.table.filters.q}
            onChange={(e) => list.table.setFilter('q', e.target.value)}
          />
        }
        empty={list.table.filtered ? t('table.noMatches') : t('palettes.empty')}
      />

      {modal.mode === 'view' && modal.record ? (
        <DetailModal
          title={modal.record.name}
          id={modal.record.id}
          json={modal.record}
          onClose={modal.close}
          footer={
            <button
              type="button"
              className="btn btn-primary"
              disabled={busy || modal.record.id === current}
              onClick={() => {
                void choose(modal.record!.id);
                modal.close();
              }}
            >
              {t('palettes.makeActive')}
            </button>
          }
          sections={[
            {
              rows: [
                { label: t('palettes.colMode'), value: modal.record.dark ? t('palettes.dark') : t('palettes.light') },
                {
                  label: t('palettes.colKind'),
                  value: modal.record.builtIn ? t('palettes.builtIn') : t('palettes.custom'),
                },
                ...(modal.record.base ? [{ label: t('palettes.base'), value: modal.record.base, mono: true }] : []),
              ],
            },
            {
              title: t('palettes.colors'),
              rows: PALETTE_ROLES.filter(([role]) => modal.record!.colors[role]).map(([role, key]) => ({
                label: t(key),
                value: <ColorValue color={String(modal.record!.colors[role])} />,
              })),
            },
          ]}
        />
      ) : null}
      {modal.mode === 'json' && modal.record ? (
        <JsonViewerModal title={modal.record.name} value={modal.record} onClose={modal.close} />
      ) : null}
      {modal.mode === 'delete' && modal.record ? (
        <ConfirmModal
          title={t('palettes.deleteTitle', { name: modal.record.name })}
          body={t('palettes.deleteBody')}
          confirmLabel={t('common.delete')}
          danger
          onClose={modal.close}
          onConfirm={async () => {
            await mux.palettes.deletePalette(modal.record!.id);
            toast.success(t('common.deleted'));
            void list.reload();
            void loadActive();
          }}
        />
      ) : null}
    </div>
  );
}

function Swatches({ palette }: { palette: PaletteDto }) {
  const { t } = useTranslation();
  const c = palette.colors as Record<string, string>;
  return (
    <span
      className="palette-preview"
      style={{ background: c.background, borderColor: c.border }}
      aria-label={t('palettes.previewOf', { name: palette.name })}
      role="img"
    >
      <span className="palette-text" style={{ color: c.text }}>
        {t('palettes.sample')}
      </span>
      {PREVIEW_ROLES.map((role) => (
        <span key={role} className="palette-dot" style={{ background: c[role] }} />
      ))}
    </span>
  );
}

function ColorValue({ color }: { color: string }) {
  return (
    <span className="palette-color">
      <span className="palette-dot" style={{ background: color }} />
      <span className="mono">{color}</span>
    </span>
  );
}

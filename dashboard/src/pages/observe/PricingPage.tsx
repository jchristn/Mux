import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { mux, ApiError, type ModelPricingDto } from '../../api';
import { ConfirmModal } from '../../components/ConfirmModal';
import { DataTable, EmptyState, type Column } from '../../components/DataTable';
import { DetailModal } from '../../components/DetailModal';
import { NumberField, TextField } from '../../components/Fields';
import { FormModal } from '../../components/FormModal';
import { Icon } from '../../components/Icon';
import { JsonViewerModal } from '../../components/JsonViewerModal';
import { PageHeader } from '../../components/PageHeader';
import { usePageTitle } from '../../context/PageTitleContext';
import { useToast } from '../../context/ToastContext';
import { useLiveReload } from '../../hooks/useLiveReload';
import { useRecordModals } from '../../hooks/useRecordModals';
import { useServerTable } from '../../hooks/useServerTable';
import { useLocale } from '../../i18n/runtime';
import { formatNumber } from '../../lib/format';
import { PricingSourceBar } from './PricingSourceBar';
import { originKey, toPricingBody, toPricingForm, validatePricing, type PricingForm } from './pricingModel';

/** US dollars per million tokens, with up to four decimals. */
export function usd(locale: string, value: number): string {
  return formatNumber(locale, value, {
    style: 'currency',
    currency: 'USD',
    minimumFractionDigits: 2,
    maximumFractionDigits: 4,
  });
}

/**
 * Per-model prices (US dollars per million tokens) that usage analytics uses to estimate cost. A model with no entry
 * costs nothing in the usage figures.
 */
export function PricingPage() {
  const { t } = useTranslation();
  const locale = useLocale();
  const toast = useToast();
  usePageTitle(t('pricing.title'));
  const list = useServerTable<ModelPricingDto>('pricing', ['q'], (query) => mux.usage.listModelPricing(query));
  const modal = useRecordModals<ModelPricingDto>();
  useLiveReload(['pricing'], () => void list.reload());

  const columns: Column<ModelPricingDto>[] = [
    {
      id: 'model',
      mobile: 'title',
      header: t('pricing.colModel'),
      sortKey: 'modelId',
      pinned: true,
      className: 'mono',
      render: (p) => p.modelId,
    },
    {
      id: 'input',
      header: t('pricing.colInput'),
      sortKey: 'inputPerMTok',
      className: 'num',
      render: (p) => usd(locale, p.inputPerMTok),
    },
    {
      id: 'cached',
      header: t('pricing.colCached'),
      className: 'num',
      render: (p) => usd(locale, p.cachedInputPerMTok),
    },
    {
      id: 'output',
      header: t('pricing.colOutput'),
      sortKey: 'outputPerMTok',
      className: 'num',
      render: (p) => usd(locale, p.outputPerMTok),
    },
    {
      id: 'origin',
      header: t('pricing.colOrigin'),
      render: (p) => {
        const key = originKey(p.origin);
        if (!key) return null;
        return (
          <span className={p.origin === 'provider' ? 'pill pill-info' : 'pill'} title={p.upstream ?? undefined}>
            {t(key)}
          </span>
        );
      },
    },
  ];

  return (
    <div className="page">
      <PageHeader title={t('pricing.title')} subtitle={t('pricing.subtitle')} />
      <PricingSourceBar onChanged={() => void list.reload()} />
      <DataTable
        tableId="pricing"
        caption={t('pricing.title')}
        columns={columns}
        rows={list.data?.items ?? []}
        rowKey={(p) => p.modelId}
        loading={list.loading}
        error={list.error}
        onRetry={list.reload}
        onRefresh={list.reload}
        paging={list.paging}
        addLabel={t('pricing.add')}
        onAdd={() => modal.open('create')}
        onRowClick={(p) => modal.open('edit', p)}
        rowActions={(p) => modal.actions(p)}
        filters={
          <input
            className="input"
            type="search"
            aria-label={t('common.filterLabel')}
            placeholder={t('common.filterPlaceholder')}
            value={list.table.filters.q ?? ''}
            onChange={(e) => list.table.setFilter('q', e.target.value)}
          />
        }
        empty={
          list.table.filtered ? (
            <EmptyState icon="search" title={t('table.noMatches')} />
          ) : (
            <EmptyState
              icon="dollar"
              title={t('pricing.empty')}
              body={t('pricing.emptyBody')}
              action={
                <button type="button" className="btn btn-primary" onClick={() => modal.open('create')}>
                  <Icon name="plus" size={16} />
                  {t('pricing.add')}
                </button>
              }
            />
          )
        }
      />
      {modal.mode === 'create' || modal.mode === 'edit' ? (
        <PricingFormModal
          source={modal.record}
          mode={modal.mode}
          onClose={modal.close}
          onSaved={() => {
            modal.close();
            void list.reload();
          }}
        />
      ) : null}
      {modal.mode === 'view' && modal.record ? (
        <DetailModal
          title={modal.record.modelId}
          onClose={modal.close}
          onEdit={() => modal.open('edit', modal.record)}
          json={modal.record}
          sections={[
            {
              title: t('pricing.perMillion'),
              rows: [
                { label: t('pricing.colInput'), value: usd(locale, modal.record.inputPerMTok) },
                { label: t('pricing.colCached'), value: usd(locale, modal.record.cachedInputPerMTok) },
                { label: t('pricing.colOutput'), value: usd(locale, modal.record.outputPerMTok) },
                {
                  label: t('pricing.colOrigin'),
                  value: originKey(modal.record.origin) ? t(originKey(modal.record.origin)!) : '',
                },
                { label: t('pricing.upstream'), value: modal.record.upstream ?? '' },
              ],
            },
          ]}
        />
      ) : null}
      {modal.mode === 'json' && modal.record ? (
        <JsonViewerModal title={modal.record.modelId} value={modal.record} onClose={modal.close} />
      ) : null}
      {modal.mode === 'delete' && modal.record ? (
        <ConfirmModal
          title={t('pricing.deleteTitle', { model: modal.record.modelId })}
          body={t('pricing.deleteBody')}
          confirmLabel={t('common.delete')}
          danger
          onClose={modal.close}
          onConfirm={async () => {
            await mux.usage.deleteModelPricing(modal.record!.modelId);
            toast.success(t('common.deleted'));
            void list.reload();
          }}
        />
      ) : null}
    </div>
  );
}

function PricingFormModal({
  source,
  mode,
  onClose,
  onSaved,
}: {
  source: ModelPricingDto | null;
  mode: 'create' | 'edit';
  onClose: () => void;
  onSaved: () => void;
}) {
  const { t } = useTranslation();
  const toast = useToast();
  const [form, setForm] = useState<PricingForm>(() => toPricingForm(source, mode === 'create'));
  const [touched, setTouched] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const [exists, setExists] = useState(false);
  const problems = touched ? validatePricing(form) : {};
  const set = <K extends keyof PricingForm>(key: K, value: PricingForm[K]) => setForm((f) => ({ ...f, [key]: value }));
  const message = (key: keyof PricingForm) => (problems[key] ? t(problems[key]!) : null);

  const submit = async () => {
    setTouched(true);
    setExists(false);
    if (Object.keys(validatePricing(form)).length) return;
    setBusy(true);
    setError(null);
    try {
      const body = toPricingBody(form);
      if (mode === 'create') {
        // PUT creates or replaces; a new entry must not silently overwrite an existing model's prices.
        const taken = await mux.usage.getModelPricing(body.modelId).then(
          () => true,
          (e: unknown) => {
            if (e instanceof ApiError && e.status === 404) return false;
            throw e;
          },
        );
        if (taken) {
          setExists(true);
          setBusy(false);
          return;
        }
      }
      await mux.usage.setModelPricing(body.modelId, body);
      toast.success(t('pricing.saved', { model: body.modelId }));
      onSaved();
    } catch (e) {
      setError(e);
      setBusy(false);
    }
  };

  return (
    <FormModal
      id="pricing-form"
      title={mode === 'edit' ? t('pricing.editTitle', { model: source?.modelId ?? '' }) : t('pricing.addTitle')}
      subtitle={t('pricing.formHint')}
      size="sm"
      busy={busy}
      error={error}
      onClose={onClose}
      onSubmit={submit}
    >
      <TextField
        id="pr-model"
        label={t('pricing.colModel')}
        hint={mode === 'edit' ? t('pricing.modelIdFixed') : t('pricing.modelIdHint')}
        value={form.modelId}
        onChange={(v) => set('modelId', v)}
        error={exists ? t('pricing.exists') : message('modelId')}
        disabled={mode === 'edit'}
        mono
        autoFocus={mode === 'create'}
      />
      <NumberField
        id="pr-input"
        label={t('pricing.colInput')}
        value={form.inputPerMTok}
        onChange={(v) => set('inputPerMTok', v)}
        error={message('inputPerMTok')}
        min={0}
        step="any"
      />
      <NumberField
        id="pr-cached"
        label={t('pricing.colCached')}
        hint={t('pricing.cachedHint')}
        value={form.cachedInputPerMTok}
        onChange={(v) => set('cachedInputPerMTok', v)}
        error={message('cachedInputPerMTok')}
        min={0}
        step="any"
      />
      <NumberField
        id="pr-output"
        label={t('pricing.colOutput')}
        value={form.outputPerMTok}
        onChange={(v) => set('outputPerMTok', v)}
        error={message('outputPerMTok')}
        min={0}
        step="any"
      />
    </FormModal>
  );
}

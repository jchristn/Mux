import { useCallback, useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { mux, type PricingProviderSummary, type PricingSourceStatus } from '../../api';
import { useToast } from '../../context/ToastContext';
import { useLiveReload } from '../../hooks/useLiveReload';
import { useLocale } from '../../i18n/runtime';
import { formatDateTime } from '../../lib/format';
import { sourceLines } from './pricingModel';

/**
 * The pricing source above the price list: a picker (pricing.json or a provider such as Weathertop), a Refresh
 * button, and how fresh the prices are. Calls `onChanged` after a switch or refresh so the list reloads.
 */
export function PricingSourceBar({ onChanged }: { onChanged: () => void }) {
  const { t } = useTranslation();
  const locale = useLocale();
  const toast = useToast();
  const [status, setStatus] = useState<PricingSourceStatus | null>(null);
  const [providers, setProviders] = useState<PricingProviderSummary[]>([]);
  const [busy, setBusy] = useState(false);

  const load = useCallback(async () => {
    try {
      const [next, page] = await Promise.all([
        mux.usage.getPricingSource(),
        mux.usage.listPricingProviders({ pageSize: 100 }),
      ]);
      setStatus(next);
      setProviders(page.items);
    } catch {
      // The price list shows the connection error; the bar stays as it was.
    }
  }, []);
  useEffect(() => void load(), [load]);
  useLiveReload(['pricing', 'settings'], () => void load());

  const choose = async (source: string) => {
    setBusy(true);
    try {
      const next = await mux.usage.setPricingSource({ source, refresh: true });
      setStatus(next);
      toast.success(t('pricing.switched', { source: next.displayName }));
      if (next.lastError) toast.error(t('pricing.refreshFailed', { message: next.lastError }));
      onChanged();
    } catch (e) {
      toast.error(e instanceof Error ? e.message : String(e));
    } finally {
      setBusy(false);
    }
  };

  const refresh = async () => {
    setBusy(true);
    try {
      const result = await mux.usage.refreshPricing();
      if (result.success)
        toast.success(
          t('pricing.refreshed', { source: status?.displayName ?? result.source, models: result.modelCount }),
        );
      else toast.error(t('pricing.refreshFailed', { message: result.message }));
      await load();
      onChanged();
    } catch (e) {
      toast.error(e instanceof Error ? e.message : String(e));
    } finally {
      setBusy(false);
    }
  };

  if (!status) return null;
  const lines = sourceLines(status, (utc) => formatDateTime(locale, utc));
  return (
    <div className="pricing-source" data-testid="pricing-source">
      <label htmlFor="pricing-source-select">{t('pricing.sourceLabel')}</label>{' '}
      <select
        id="pricing-source-select"
        className="select select-sm"
        title={t('pricing.sourceHint')}
        value={status.source}
        disabled={busy}
        onChange={(e) => void choose(e.target.value)}
      >
        {providers.map((p) => (
          <option key={p.name} value={p.name} title={p.description}>
            {p.displayName}
          </option>
        ))}
      </select>{' '}
      {status.remote ? (
        <button
          type="button"
          className="btn btn-sm"
          disabled={busy || status.refreshing}
          onClick={() => void refresh()}
        >
          {busy || status.refreshing ? t('pricing.refreshing') : t('pricing.refresh')}
        </button>
      ) : null}
      {lines.map((line) => (
        <p key={line.key} className={line.key === 'pricing.statusError' ? 'muted error-text' : 'muted'}>
          {t(line.key, line.values)}
        </p>
      ))}
      {status.notices.map((notice) => (
        <p key={notice} className="muted">
          {notice}
        </p>
      ))}
    </div>
  );
}

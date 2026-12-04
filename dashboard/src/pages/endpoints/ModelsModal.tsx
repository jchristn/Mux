import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { mux, type EndpointDto, type EndpointModelsDto } from '../../api';
import { StatePill } from '../../components/Badges';
import { ErrorBanner } from '../../components/ErrorBanner';
import { Modal } from '../../components/Modal';
import { Loading } from '../../components/Spinner';
import { useToast } from '../../context/ToastContext';

/** The models an endpoint's server offers; selected ones become new endpoints that copy its connection. */
export function ModelsModal({
  endpoint,
  onClose,
  onImported,
}: {
  endpoint: EndpointDto;
  onClose: () => void;
  onImported: () => void;
}) {
  const { t } = useTranslation();
  const toast = useToast();
  const [result, setResult] = useState<EndpointModelsDto | null>(null);
  const [error, setError] = useState<unknown>(null);
  const [selected, setSelected] = useState<Set<string>>(new Set());
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    let live = true;
    mux.endpoints.listEndpointModels(endpoint.id!).then(
      (r) => live && setResult(r),
      (e) => live && setError(e),
    );
    return () => {
      live = false;
    };
  }, [endpoint.id]);

  const toggle = (model: string) =>
    setSelected((current) => {
      const next = new Set(current);
      if (next.has(model)) next.delete(model);
      else next.add(model);
      return next;
    });

  const importSelected = async () => {
    setBusy(true);
    try {
      const page = await mux.endpoints.importEndpointModels({ source: endpoint.id ?? endpoint.name, models: [...selected] });
      toast.success(t('endpoints.imported', { count: page?.items?.length ?? selected.size }));
      onImported();
      onClose();
    } catch (e) {
      setError(e);
      setBusy(false);
    }
  };

  return (
    <Modal
      title={t('endpoints.modelsTitle', { name: endpoint.name })}
      subtitle={t('endpoints.modelsSubtitle')}
      size="lg"
      onClose={onClose}
      blocking={busy}
      footer={
        <>
          <button type="button" className="btn" onClick={onClose} disabled={busy}>
            {t('common.close')}
          </button>
          <button type="button" className="btn btn-primary" disabled={busy || !selected.size} onClick={importSelected}>
            {t('endpoints.importSelected', { count: selected.size })}
          </button>
        </>
      }
    >
      <div className="form-stack">
        {error ? <ErrorBanner error={error} /> : null}
        {!result && !error ? <Loading /> : null}
        {result && !result.success ? (
          <ErrorBanner error={new Error(result.errorMessage || result.errorCode || '')} />
        ) : null}
        {result?.success && !result.models.length ? <p className="muted">{t('endpoints.modelsEmpty')}</p> : null}
        {result?.success && result.models.length ? (
          <ul className="check-list" data-testid="endpoint-models">
            {result.models.map((model) => (
              <li key={model}>
                <label className="checkbox">
                  <input
                    type="checkbox"
                    checked={selected.has(model)}
                    disabled={model === result.configuredModel}
                    aria-label={t('endpoints.selectModel', { model })}
                    onChange={() => toggle(model)}
                  />
                  <span className="mono">{model}</span>
                  {model === result.configuredModel ? (
                    <StatePill tone="accent" label={t('endpoints.modelsConfigured')} />
                  ) : null}
                </label>
              </li>
            ))}
          </ul>
        ) : null}
      </div>
    </Modal>
  );
}

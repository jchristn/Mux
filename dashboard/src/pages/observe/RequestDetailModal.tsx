import { useEffect, useState } from 'react';
import { useTranslation } from 'react-i18next';
import { api, requestHistoryApi, type RequestHistoryEntry } from '../../api';
import { MethodBadge, StatePill, StatusCodeBadge } from '../../components/Badges';
import { CodeBlock } from '../../components/CodeBlock';
import { Collapsible } from '../../components/Collapsible';
import { CopyableId } from '../../components/CopyButton';
import { ErrorBanner } from '../../components/ErrorBanner';
import { Modal } from '../../components/Modal';
import { Loading } from '../../components/Spinner';
import { useLocale } from '../../i18n/runtime';
import { formatBytes, formatDateTime, formatDuration } from '../../lib/format';
import { headerEntries } from '../../lib/headers';

function Headers({ headers }: { headers: unknown }) {
  const { t } = useTranslation();
  const entries = headerEntries(headers);
  if (!entries.length) return <p className="small muted">{t('requests.noHeaders')}</p>;
  return (
    <dl className="kv-grid mono">
      {entries.map(([k, v]) => (
        <div key={k} className="kv-row">
          <dt>{k}</dt>
          <dd>{v}</dd>
        </div>
      ))}
    </dl>
  );
}

function Body({ entry, which }: { entry: RequestHistoryEntry; which: 'request' | 'response' }) {
  const { t } = useTranslation();
  const locale = useLocale();
  const body = which === 'request' ? entry.requestBody : entry.responseBody;
  const truncated = which === 'request' ? entry.requestBodyTruncated : entry.responseBodyTruncated;
  const bytes = which === 'request' ? entry.requestBytes : entry.responseBytes;
  if (entry.bodiesExcluded) return <p className="small muted">{t('requests.bodiesExcluded')}</p>;
  if (!body) return <p className="small muted">{t('requests.noBody')}</p>;
  return (
    <>
      {truncated ? (
        <p className="small warning-text">
          {t('requests.truncated', { shown: formatBytes(locale, body.length), total: formatBytes(locale, bytes) })}
        </p>
      ) : null}
      <CodeBlock text={body} pretty />
    </>
  );
}

/**
 * The request inspector: when, status, timing, sizes, caller, then the captured headers and bodies. Bodies are never
 * captured for relayed routes (the cloud stores no conversation content), and the record says so.
 */
export function RequestDetailModal({ entry, onClose }: { entry: RequestHistoryEntry; onClose: () => void }) {
  const { t } = useTranslation();
  const locale = useLocale();
  const [detail, setDetail] = useState<RequestHistoryEntry | null>(null);
  const [error, setError] = useState<unknown>(null);

  useEffect(() => {
    let live = true;
    requestHistoryApi
      .get(api, entry.id)
      .then((d) => live && setDetail(d))
      .catch((e: unknown) => live && setError(e));
    return () => {
      live = false;
    };
  }, [entry.id]);

  const d = detail ?? entry;
  return (
    <Modal
      size="xl"
      title={
        <span className="row">
          <MethodBadge method={d.method} />
          <span className="mono break-anywhere">{d.path}</span>
        </span>
      }
      subtitle={<CopyableId value={d.id} label={t('common.id')} />}
      onClose={onClose}
      footer={
        <button type="button" className="btn" onClick={onClose}>
          {t('common.close')}
        </button>
      }
    >
      <div className="form-stack" data-testid="request-detail">
        {error ? <ErrorBanner error={error} /> : null}
        <Collapsible title={t('requests.sectionSummary')} copyValue={JSON.stringify(d, null, 2)}>
          <dl className="kv-grid">
            <div className="kv-row">
              <dt>{t('requests.colStatus')}</dt>
              <dd>
                <StatusCodeBadge code={d.statusCode} />
              </dd>
            </div>
            <div className="kv-row">
              <dt>{t('requests.colDuration')}</dt>
              <dd>{formatDuration(locale, d.durationMs)}</dd>
            </div>
            <div className="kv-row">
              <dt>{t('requests.colWhen')}</dt>
              <dd>{formatDateTime(locale, d.createdUtc)}</dd>
            </div>
            <div className="kv-row">
              <dt>{t('requests.requestId')}</dt>
              <dd>
                <CopyableId value={d.requestId} />
              </dd>
            </div>
            {d.query ? (
              <div className="kv-row">
                <dt>{t('requests.query')}</dt>
                <dd className="mono">{d.query}</dd>
              </div>
            ) : null}
            <div className="kv-row">
              <dt>{t('requests.sizes')}</dt>
              <dd>
                {t('requests.sizesValue', {
                  request: formatBytes(locale, d.requestBytes),
                  response: formatBytes(locale, d.responseBytes),
                })}
              </dd>
            </div>
            <div className="kv-row">
              <dt>{t('requests.sourceIp')}</dt>
              <dd className="mono">{d.sourceIp}</dd>
            </div>
            <div className="kv-row">
              <dt>{t('requests.authScheme')}</dt>
              <dd className="mono">{d.authScheme || t('common.none')}</dd>
            </div>
            <div className="kv-row">
              <dt>{t('requests.userAgent')}</dt>
              <dd className="mono break-anywhere">{d.userAgent || t('common.none')}</dd>
            </div>
            <div className="kv-row">
              <dt>{t('requests.colRelayed')}</dt>
              <dd>
                {d.isRelayed ? (
                  <StatePill tone="info" label={t('requests.relayed')} />
                ) : (
                  <span className="muted">{t('requests.local')}</span>
                )}
              </dd>
            </div>
          </dl>
        </Collapsible>
        {!detail && !error ? <Loading /> : null}
        {detail ? (
          <>
            <Collapsible
              title={t('requests.sectionRequestHeaders')}
              copyValue={JSON.stringify(Object.fromEntries(headerEntries(detail.requestHeaders)), null, 2)}
            >
              <Headers headers={detail.requestHeaders} />
            </Collapsible>
            <Collapsible title={t('requests.sectionRequestBody')} copyValue={detail.requestBody ?? ''}>
              <Body entry={detail} which="request" />
            </Collapsible>
            <Collapsible
              title={t('requests.sectionResponseHeaders')}
              copyValue={JSON.stringify(Object.fromEntries(headerEntries(detail.responseHeaders)), null, 2)}
            >
              <Headers headers={detail.responseHeaders} />
            </Collapsible>
            <Collapsible title={t('requests.sectionResponseBody')} copyValue={detail.responseBody ?? ''}>
              <Body entry={detail} which="response" />
            </Collapsible>
          </>
        ) : null}
      </div>
    </Modal>
  );
}

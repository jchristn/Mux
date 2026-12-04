import type { ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { CodeBlock } from './CodeBlock';
import { CopyableId } from './CopyButton';
import { Modal } from './Modal';

/** One labeled value in a detail section. `mono` renders ids, paths, and code in the mono font. */
export interface DetailRow {
  label: string;
  value: ReactNode;
  mono?: boolean;
  /** Long text (a prompt, a command line) shown as a code block under the label. */
  block?: boolean;
}

export interface DetailSection {
  title?: string;
  rows: DetailRow[];
}

/**
 * The read-only record inspector (DASHBOARD_STYLE_AND_USABILITY.md "Forms, Modals"): a title, the copyable record id
 * in the header, sectioned key/value grids, and the raw JSON at the end.
 */
export function DetailModal({
  title,
  id,
  sections,
  json,
  onClose,
  onEdit,
  footer,
}: {
  title: string;
  id?: string | null;
  sections: DetailSection[];
  json?: unknown;
  onClose: () => void;
  onEdit?: () => void;
  footer?: ReactNode;
}) {
  const { t } = useTranslation();
  return (
    <Modal
      title={title}
      subtitle={id ? <CopyableId value={id} label={t('common.id')} /> : undefined}
      size="lg"
      onClose={onClose}
      footer={
        <>
          {footer}
          {onEdit ? (
            <button type="button" className="btn btn-primary" onClick={onEdit}>
              {t('common.edit')}
            </button>
          ) : null}
          <button type="button" className="btn" onClick={onClose}>
            {t('common.close')}
          </button>
        </>
      }
    >
      <div className="form-stack">
        {sections.map((section, index) => (
          <section key={index} className="detail-section">
            {section.title ? <h3 className="section-title">{section.title}</h3> : null}
            <dl className="kv-grid">
              {section.rows.map((row) => (
                <div key={row.label} className={'kv-row' + (row.block ? ' kv-block' : '')}>
                  <dt>{row.label}</dt>
                  <dd className={row.mono ? 'mono' : undefined}>
                    {row.block && typeof row.value === 'string' ? (
                      <CodeBlock text={row.value} label={row.label} />
                    ) : row.value === null || row.value === undefined || row.value === '' ? (
                      <span className="muted">{t('common.none')}</span>
                    ) : (
                      row.value
                    )}
                  </dd>
                </div>
              ))}
            </dl>
          </section>
        ))}
        {json !== undefined ? (
          <section className="detail-section">
            <h3 className="section-title">{t('modal.jsonTitle')}</h3>
            <CodeBlock text={JSON.stringify(json, null, 2)} label={t('modal.jsonTitle')} />
          </section>
        ) : null}
      </div>
    </Modal>
  );
}

import type { FormEvent, ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { ErrorBanner } from './ErrorBanner';
import { Modal, type ModalSize } from './Modal';

/**
 * A create or edit dialog: a form whose submit button sits in the footer (primary action right-aligned), a summary
 * error at the top, and a blocking state while saving.
 */
export function FormModal({
  id,
  title,
  subtitle,
  size = 'md',
  busy,
  error,
  showError = true,
  submitLabel,
  onSubmit,
  onClose,
  children,
  extraFooter,
}: {
  id: string;
  title: string;
  subtitle?: ReactNode;
  size?: ModalSize;
  busy: boolean;
  error: unknown;
  /** False when every error is shown inline next to its field. */
  showError?: boolean;
  submitLabel?: string;
  onSubmit: () => void | Promise<void>;
  onClose: () => void;
  children: ReactNode;
  extraFooter?: ReactNode;
}) {
  const { t } = useTranslation();
  const submit = (event: FormEvent) => {
    event.preventDefault();
    void onSubmit();
  };
  return (
    <Modal
      title={title}
      subtitle={subtitle}
      size={size}
      onClose={onClose}
      blocking={busy}
      footer={
        <>
          {extraFooter}
          <button type="button" className="btn" onClick={onClose} disabled={busy}>
            {t('common.cancel')}
          </button>
          <button type="submit" form={id} className="btn btn-primary" disabled={busy} data-testid={id + '-submit'}>
            {busy ? t('common.saving') : (submitLabel ?? t('common.save'))}
          </button>
        </>
      }
    >
      <form id={id} className="form-stack" onSubmit={submit} noValidate>
        {error && showError ? <ErrorBanner error={error} /> : null}
        {children}
      </form>
    </Modal>
  );
}

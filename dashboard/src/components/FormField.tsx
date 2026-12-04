import { useMemo, type ReactNode } from 'react';
import { useTranslation } from 'react-i18next';
import { fieldErrors } from '../lib/errors';

/**
 * Inline validation (DASHBOARD_STYLE_AND_USABILITY.md "Forms"): the localized message for each field a 400 named
 * (`errors[]`, or `field` with `detailCode`), so the message sits beside the input instead of only in a banner.
 * Returns a lookup by the server's field name; null when the field has no error.
 */
export function useServerFieldErrors(error: unknown): (field: string) => string | null {
  const { t, i18n } = useTranslation();
  const messages = useMemo(() => fieldErrors(error), [error]);
  return (field: string) => {
    const item = messages[field];
    if (!item) return null;
    return i18n.exists(item.key) ? t(item.key, item.values) : item.fallback;
  };
}

/** A labeled field with its inline error (from the client or the server) or hint, wired for screen readers. */
export function FormField({
  id,
  label,
  error,
  hint,
  children,
}: {
  id: string;
  label: string;
  error?: string | null;
  hint?: string;
  children: ReactNode;
}) {
  return (
    <div className="field">
      <label htmlFor={id}>{label}</label>
      {children}
      {error ? (
        <span id={id + '-msg'} className="field-error" role="alert">
          {error}
        </span>
      ) : hint ? (
        <span id={id + '-msg'} className="field-hint">
          {hint}
        </span>
      ) : null}
    </div>
  );
}

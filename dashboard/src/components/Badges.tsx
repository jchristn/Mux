import { useTranslation } from 'react-i18next';

export function MethodBadge({ method }: { method: string }) {
  return <span className={'method method-' + method.toUpperCase()}>{method.toUpperCase()}</span>;
}

/** Status code with a symbol so failures do not rely on color alone. */
export function StatusCodeBadge({ code }: { code: number }) {
  const ok = code < 400;
  return (
    <span className={'pill ' + (ok ? 'pill-success' : 'pill-danger')}>
      <span aria-hidden="true">{ok ? '✓' : '✕'}</span>
      {code}
    </span>
  );
}

export function YesNo({ value }: { value: boolean | undefined }) {
  const { t } = useTranslation();
  return <span className={'pill ' + (value ? 'pill-success' : '')}>{value ? t('common.yes') : t('common.no')}</span>;
}

/** A state pill with a dot: tone sets the color, the text carries the meaning (never color alone). */
export function StatePill({
  tone,
  label,
  title,
}: {
  tone: 'success' | 'warning' | 'danger' | 'info' | 'neutral' | 'accent';
  label: string;
  title?: string;
}) {
  return (
    <span className={'pill pill-' + tone} title={title}>
      <span className="dot" aria-hidden="true" />
      {label}
    </span>
  );
}

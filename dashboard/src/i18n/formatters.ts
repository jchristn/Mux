/**
 * The i18n formatter entry point (I18N.md "Required runtime foundation"). The helpers live in the shared
 * `lib/format.ts` so the mobile app uses the same ones; every helper takes the locale explicitly.
 */
export {
  formatBytes,
  formatCurrency,
  formatDate,
  formatDateTime,
  formatDuration,
  formatList,
  formatNumber,
  formatPercent,
  formatRelativeTime,
  formatTime,
} from '../lib/format';

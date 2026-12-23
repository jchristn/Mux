import { useMuxEvents } from '../context/EventsContext';
import { usePollingFallback } from './usePollingFallback';

/**
 * Keep a list current: reload when the server reports a change to one of `sections` (a `config_changed` section, or
 * `endpoints` and `sessions` for their own frames, `pricing` for `pricing_refreshed`), and poll every 30 seconds while the socket is down. Reloads are
 * skipped while a dialog is open so an edit in progress is not disturbed.
 */
export function useLiveReload(sections: string[], reload: () => void): void {
  useMuxEvents((event) => {
    const section =
      event.eventType === 'config_changed'
        ? (event.section ?? '')
        : event.eventType === 'endpoints_changed'
          ? 'endpoints'
          : event.eventType === 'sessions_changed'
            ? 'sessions'
            : event.eventType === 'pricing_refreshed'
              ? 'pricing'
              : '';
    if (!section || !sections.includes(section)) return;
    if (document.querySelector('[role="dialog"], [role="alertdialog"]')) return;
    reload();
  });
  usePollingFallback(reload);
}

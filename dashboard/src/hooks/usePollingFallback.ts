import { useEffect, useRef } from 'react';
import { useEvents } from '../context/EventsContext';

/** Default polling interval while live updates are down: 30 seconds. */
export const POLL_INTERVAL_MS = 30_000;

/**
 * Polling fallback (DASHBOARD_STYLE_AND_USABILITY.md "Live Updates"): while the account events socket is not open,
 * call `refresh` every `intervalMs`. Ticks are skipped while the tab is hidden or a dialog is open, so an edit in
 * progress is never disturbed; the socket's own events take over again once it reconnects.
 */
export function usePollingFallback(refresh: () => void, intervalMs: number = POLL_INTERVAL_MS): boolean {
  const { state } = useEvents();
  const latest = useRef(refresh);
  latest.current = refresh;
  const polling = state !== 'open';

  useEffect(() => {
    if (!polling) return;
    const timer = setInterval(() => {
      if (document.visibilityState === 'hidden') return;
      if (document.querySelector('[role="dialog"], [role="alertdialog"]')) return;
      latest.current();
    }, intervalMs);
    return () => clearInterval(timer);
  }, [polling, intervalMs]);

  return polling;
}

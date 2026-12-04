import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import { api, healthApi, type HealthResponse } from '../api';

interface ServerInfoValue {
  health: HealthResponse | null;
  /** False after a failed health check, until one succeeds. */
  healthy: boolean;
  /** Check now (the Settings page polls this while the server restarts). */
  check: () => Promise<boolean>;
}

const ServerInfoContext = createContext<ServerInfoValue | null>(null);

/** Health polling interval: 15 seconds. */
export const HEALTH_INTERVAL_MS = 15_000;

/** The server's health and version (`GET /v3.0/api/health`, anonymous), polled for the topbar. */
export function ServerInfoProvider({ children }: { children: ReactNode }) {
  const [health, setHealth] = useState<HealthResponse | null>(null);
  const [healthy, setHealthy] = useState(true);

  const check = useCallback(async () => {
    try {
      const result = await healthApi.get(api);
      setHealth(result);
      setHealthy(true);
      return true;
    } catch {
      setHealthy(false);
      return false;
    }
  }, []);

  useEffect(() => {
    void check();
    const timer = setInterval(() => {
      if (document.visibilityState !== 'hidden') void check();
    }, HEALTH_INTERVAL_MS);
    return () => clearInterval(timer);
  }, [check]);

  const value = useMemo(() => ({ health, healthy, check }), [health, healthy, check]);
  return <ServerInfoContext.Provider value={value}>{children}</ServerInfoContext.Provider>;
}

export function useServerInfo(): ServerInfoValue {
  const value = useContext(ServerInfoContext);
  if (!value) throw new Error('useServerInfo must be used inside ServerInfoProvider');
  return value;
}

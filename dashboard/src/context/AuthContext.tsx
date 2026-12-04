import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import { configureClient, mux, type AuthContextDto } from '../api';
import { relayBase } from '../lib/basePath';
import { takeBootstrapCode } from '../lib/bootstrapCode';

export type AuthStatus = 'loading' | 'authenticated' | 'anonymous';

interface AuthValue {
  status: AuthStatus;
  /** Who the server sees (`GET /v3.0/api/auth/context`), once signed in. */
  context: AuthContextDto | null;
  /** True when the page reaches the machine through the Mux Cloud relay. */
  relayed: boolean;
  /** True when the session ended on its own (expired, or the server restarted) rather than by signing out. */
  expired: boolean;
  /** Exchange an API key for a session cookie. Throws ApiError when it is not accepted. */
  signIn: (apiKey: string) => Promise<void>;
  logout: () => Promise<void>;
  reload: () => Promise<void>;
}

const AuthContext = createContext<AuthValue | null>(null);

/**
 * Dashboard sign-in (`REST_API.md` "Authentication"). The page carries no secret: a host that opened it as
 * `/dashboard#code=<bootstrap code>` is signed in by exchanging that code; otherwise an existing session cookie is
 * reused, or the sign-in page asks for the API key. Behind the Mux Cloud relay the machine's forwarder authenticates
 * every call, so there is nothing to sign in to.
 */
export function AuthProvider({ children }: { children: ReactNode }) {
  const [status, setStatus] = useState<AuthStatus>('loading');
  const [context, setContext] = useState<AuthContextDto | null>(null);
  const [expired, setExpired] = useState(false);
  const relayed = relayBase() !== '';

  const reload = useCallback(async () => {
    try {
      await mux.authentication.getAuthSession();
      let ctx: AuthContextDto | null = null;
      try {
        ctx = await mux.authentication.getAuthContext();
      } catch {
        // The chips fall back to the session scheme.
      }
      setContext(ctx);
      setStatus('authenticated');
    } catch {
      setContext(null);
      setStatus('anonymous');
    }
  }, []);

  useEffect(() => {
    configureClient({
      onUnauthorized: () => {
        setStatus((current) => {
          if (current === 'authenticated') setExpired(true);
          return 'anonymous';
        });
      },
    });
    const code = takeBootstrapCode(window.location, window.history);
    const first = code
      ? mux.authentication.createAuthSession({ bootstrapCode: code }).then(
          () => true,
          () => false,
        )
      : Promise.resolve(false);
    void first.then(() => reload());
  }, [reload]);

  const signIn = useCallback(
    async (apiKey: string) => {
      await mux.authentication.createAuthSession({ apiKey: apiKey.trim() });
      setExpired(false);
      await reload();
    },
    [reload],
  );

  const logout = useCallback(async () => {
    try {
      await mux.authentication.deleteAuthSession();
    } catch {
      // The local state is what matters; the cookie expires on its own.
    }
    setContext(null);
    setExpired(false);
    setStatus('anonymous');
  }, []);

  const value = useMemo<AuthValue>(
    () => ({ status, context, relayed, expired, signIn, logout, reload }),
    [status, context, relayed, expired, signIn, logout, reload],
  );
  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth(): AuthValue {
  const value = useContext(AuthContext);
  if (!value) throw new Error('useAuth must be used inside AuthProvider');
  return value;
}

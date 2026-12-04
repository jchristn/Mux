import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from 'react';
import { api, sessionApi } from '../api';
import { MuxSocket, type MuxEvent, type SocketLike, type SocketState } from '../lib/muxSocket';
import { useAuth } from './AuthContext';

type Listener = (event: MuxEvent) => void;

interface EventsValue {
  state: SocketState;
  subscribe: (listener: Listener) => () => void;
}

const EventsContext = createContext<EventsValue | null>(null);

/** One `/v3.0/ws` socket per signed-in tab, opened with a ticket from `POST /v3.0/api/ws-tickets`. */
export function EventsProvider({ children }: { children: ReactNode }) {
  const { status, reload } = useAuth();
  const [state, setState] = useState<SocketState>('closed');
  const listeners = useRef(new Set<Listener>());

  useEffect(() => {
    if (status !== 'authenticated') return;
    const client = new MuxSocket({
      getUrl: async () => {
        const ticket = await sessionApi.wsTicket(api);
        return api.wsUrl('/v3.0/ws', { ticket: ticket.ticket }, window.location.origin);
      },
      socketFactory: (url) => new WebSocket(url) as unknown as SocketLike,
      onEvent: (event) => {
        for (const listener of listeners.current) listener(event);
      },
      onStateChange: setState,
      onRefused: () => void reload(),
    });
    client.start();
    return () => client.stop();
  }, [status, reload]);

  const subscribe = useCallback((listener: Listener) => {
    listeners.current.add(listener);
    return () => {
      listeners.current.delete(listener);
    };
  }, []);

  const value = useMemo(() => ({ state, subscribe }), [state, subscribe]);
  return <EventsContext.Provider value={value}>{children}</EventsContext.Provider>;
}

export function useEvents(): EventsValue {
  const value = useContext(EventsContext);
  if (!value) throw new Error('useEvents must be used inside EventsProvider');
  return value;
}

/** Subscribe to server frames for the lifetime of a component. */
export function useMuxEvents(listener: Listener): void {
  const { subscribe } = useEvents();
  const latest = useRef(listener);
  latest.current = listener;
  useEffect(() => subscribe((event) => latest.current(event)), [subscribe]);
}

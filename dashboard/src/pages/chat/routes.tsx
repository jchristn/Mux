import { lazy } from 'react';
import type { RouteObject } from 'react-router';

const ChatPage = lazy(() => import('./ChatPage').then((m) => ({ default: m.ChatPage })));

/** The chat page group's routes; pages load lazily, one chunk each. */
export const ROUTES: RouteObject[] = [{ path: '/chat', element: <ChatPage /> }];

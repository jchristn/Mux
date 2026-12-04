import { lazy } from 'react';
import type { RouteObject } from 'react-router';
import { ROUTES as CHAT } from './chat/routes';
import { ROUTES as CONFIG } from './config/routes';
import { ROUTES as OBSERVE } from './observe/routes';
import { ROUTES as SYSTEM } from './system/routes';
import { ROUTES as WORKSPACE } from './workspace/routes';

/** Lazily loaded pages, one chunk each, so the first paint loads only the shell and the current page. */
const HomePage = lazy(() => import('./home/HomePage').then((m) => ({ default: m.HomePage })));
const EndpointsPage = lazy(() => import('./endpoints/EndpointsPage').then((m) => ({ default: m.EndpointsPage })));

/** The signed-in routes (ROUTES.md). */
export const APP_ROUTES: RouteObject[] = [
  { path: '/', element: <HomePage /> },
  { path: '/endpoints', element: <EndpointsPage /> },
  ...CHAT,
  ...CONFIG,
  ...OBSERVE,
  ...SYSTEM,
  ...WORKSPACE,
];

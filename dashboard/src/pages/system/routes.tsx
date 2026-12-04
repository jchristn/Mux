import { lazy } from 'react';
import type { RouteObject } from 'react-router';

const SettingsPage = lazy(() => import('./SettingsPage').then((m) => ({ default: m.SettingsPage })));
const PalettesPage = lazy(() => import('./PalettesPage').then((m) => ({ default: m.PalettesPage })));
const ExplorerPage = lazy(() => import('./ExplorerPage').then((m) => ({ default: m.ExplorerPage })));
const SyncPage = lazy(() => import('./SyncPage').then((m) => ({ default: m.SyncPage })));

/** The system page group's routes; pages load lazily, one chunk each. */
export const ROUTES: RouteObject[] = [
  { path: '/settings', element: <SettingsPage /> },
  { path: '/palettes', element: <PalettesPage /> },
  { path: '/explorer', element: <ExplorerPage /> },
  { path: '/sync', element: <SyncPage /> },
];

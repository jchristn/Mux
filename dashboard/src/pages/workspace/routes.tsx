import { lazy } from 'react';
import type { RouteObject } from 'react-router';

const SessionsPage = lazy(() => import('./SessionsPage').then((m) => ({ default: m.SessionsPage })));
const MemoryPage = lazy(() => import('./MemoryPage').then((m) => ({ default: m.MemoryPage })));
const WorktreesPage = lazy(() => import('./WorktreesPage').then((m) => ({ default: m.WorktreesPage })));
const ProcessesPage = lazy(() => import('./ProcessesPage').then((m) => ({ default: m.ProcessesPage })));
const SkillsPage = lazy(() => import('./SkillsPage').then((m) => ({ default: m.SkillsPage })));

/** The workspace page group's routes; pages load lazily, one chunk each. */
export const ROUTES: RouteObject[] = [
  { path: '/sessions', element: <SessionsPage /> },
  { path: '/memory', element: <MemoryPage /> },
  { path: '/worktrees', element: <WorktreesPage /> },
  { path: '/processes', element: <ProcessesPage /> },
  { path: '/skills', element: <SkillsPage /> },
];

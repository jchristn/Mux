import { lazy } from 'react';
import type { RouteObject } from 'react-router';

const RequestHistoryPage = lazy(() => import('./RequestHistoryPage').then((m) => ({ default: m.RequestHistoryPage })));
const AuditPage = lazy(() => import('./AuditPage').then((m) => ({ default: m.AuditPage })));
const PricingPage = lazy(() => import('./PricingPage').then((m) => ({ default: m.PricingPage })));
const UsagePage = lazy(() => import('./UsagePage').then((m) => ({ default: m.UsagePage })));
const RunsPage = lazy(() => import('./RunsPage').then((m) => ({ default: m.RunsPage })));

/** The observe page group's routes; pages load lazily, one chunk each. */
export const ROUTES: RouteObject[] = [
  { path: '/requests', element: <RequestHistoryPage /> },
  { path: '/audit', element: <AuditPage /> },
  { path: '/pricing', element: <PricingPage /> },
  { path: '/usage', element: <UsagePage /> },
  { path: '/runs', element: <RunsPage /> },
];

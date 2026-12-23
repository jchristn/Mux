import { lazy } from 'react';
import type { RouteObject } from 'react-router';

const McpPage = lazy(() => import('./McpPage').then((m) => ({ default: m.McpPage })));
const PromptsPage = lazy(() => import('./PromptsPage').then((m) => ({ default: m.PromptsPage })));
const SubagentsPage = lazy(() => import('./SubagentsPage').then((m) => ({ default: m.SubagentsPage })));
const HooksPage = lazy(() => import('./HooksPage').then((m) => ({ default: m.HooksPage })));
const CommandsPage = lazy(() => import('./CommandsPage').then((m) => ({ default: m.CommandsPage })));
const ApprovalRulesPage = lazy(() => import('./ApprovalRulesPage').then((m) => ({ default: m.ApprovalRulesPage })));
const RoutingPage = lazy(() => import('./RoutingPage').then((m) => ({ default: m.RoutingPage })));
const KeybindingsPage = lazy(() => import('./KeybindingsPage').then((m) => ({ default: m.KeybindingsPage })));

/** The Configure page group's routes; pages load lazily, one chunk each. */
export const ROUTES: RouteObject[] = [
  { path: '/mcp-servers', element: <McpPage /> },
  { path: '/prompts', element: <PromptsPage /> },
  { path: '/subagents', element: <SubagentsPage /> },
  { path: '/hooks', element: <HooksPage /> },
  { path: '/commands', element: <CommandsPage /> },
  { path: '/keybindings', element: <KeybindingsPage /> },
  { path: '/approval-rules', element: <ApprovalRulesPage /> },
  { path: '/routing', element: <RoutingPage /> },
];

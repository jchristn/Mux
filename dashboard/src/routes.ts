/** Navigation: the route inventory in ROUTES.md, grouped by workflow. Keys are catalog keys under `nav.`. */
export interface NavItem {
  to: string;
  key: string;
  icon: string;
  end?: boolean;
}

export interface NavGroup {
  key: string;
  items: NavItem[];
}

export const NAV_GROUPS: NavGroup[] = [
  {
    key: 'nav.groupStart',
    items: [
      { to: '/', key: 'nav.home', icon: 'home', end: true },
      { to: '/chat', key: 'nav.chat', icon: 'messages' },
      { to: '/sessions', key: 'nav.sessions', icon: 'list' },
    ],
  },
  {
    key: 'nav.groupConfigure',
    items: [
      { to: '/endpoints', key: 'nav.endpoints', icon: 'plug' },
      { to: '/mcp-servers', key: 'nav.mcp', icon: 'puzzle' },
      { to: '/prompts', key: 'nav.prompts', icon: 'fileText' },
      { to: '/subagents', key: 'nav.subagents', icon: 'bot' },
      { to: '/hooks', key: 'nav.hooks', icon: 'hook' },
      { to: '/commands', key: 'nav.commands', icon: 'zap' },
      { to: '/keybindings', key: 'nav.keybindings', icon: 'keyboard' },
      { to: '/approval-rules', key: 'nav.approvalRules', icon: 'shield' },
      { to: '/routing', key: 'nav.routing', icon: 'branch' },
      { to: '/skills', key: 'nav.skills', icon: 'tool' },
    ],
  },
  {
    key: 'nav.groupOperate',
    items: [
      { to: '/runs', key: 'nav.runs', icon: 'play' },
      { to: '/memory', key: 'nav.memory', icon: 'brain' },
      { to: '/worktrees', key: 'nav.worktrees', icon: 'branch' },
      { to: '/processes', key: 'nav.processes', icon: 'cpu' },
    ],
  },
  {
    key: 'nav.groupObserve',
    items: [
      { to: '/usage', key: 'nav.usage', icon: 'chart' },
      { to: '/pricing', key: 'nav.pricing', icon: 'dollar' },
      { to: '/requests', key: 'nav.requests', icon: 'activity' },
      { to: '/audit', key: 'nav.audit', icon: 'shield' },
    ],
  },
  {
    key: 'nav.groupSystem',
    items: [
      { to: '/settings', key: 'nav.settings', icon: 'settings' },
      { to: '/sync', key: 'nav.sync', icon: 'sync' },
      { to: '/palettes', key: 'nav.palettes', icon: 'palette' },
      { to: '/explorer', key: 'nav.explorer', icon: 'terminal' },
    ],
  },
];

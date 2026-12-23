/** Every page in the sidebar (src/routes.ts), checked by the functional and visual specs. */
export const PAGES = [
  '/',
  '/chat',
  '/sessions',
  '/endpoints',
  '/mcp-servers',
  '/prompts',
  '/subagents',
  '/hooks',
  '/commands',
  '/keybindings',
  '/approval-rules',
  '/skills',
  '/runs',
  '/memory',
  '/worktrees',
  '/processes',
  '/usage',
  '/pricing',
  '/requests',
  '/audit',
  '/settings',
  '/sync',
  '/palettes',
  '/explorer',
];

/** The URL of a dashboard page. */
export const at = (route: string) => '/dashboard' + (route === '/' ? '/' : route);

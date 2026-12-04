import { workspaceOps } from './workspace-ops';
import { workspaceSessions } from './workspace-sessions';
import { workspaceSkills } from './workspace-skills';

/** Japanese strings: the workspace page group (sessions, memory, worktrees, processes, skills). */
export const workspace = { ...workspaceSessions, ...workspaceOps, ...workspaceSkills };

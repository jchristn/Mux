import { commands, hooks, keybindings, subagents } from './config-agents';
import { mcp } from './config-mcp';
import { prompts } from './config-prompts';

/** Russian strings: the Configure page group (MCP servers, prompts, subagents, hooks, commands, keybindings). */
export const config = { mcp, prompts, subagents, hooks, commands, keybindings };

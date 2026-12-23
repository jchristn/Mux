import { commands, hooks, keybindings, subagents } from './config-agents';
import { mcp } from './config-mcp';
import { mcpImport } from './config-mcp-import';
import { approvalRules } from './config-rules';
import { prompts } from './config-prompts';

/** English source strings: the Configure page group (MCP servers, prompts, subagents, hooks, commands, keybindings). */
export const config = { mcp, mcpImport, prompts, subagents, hooks, commands, keybindings, approvalRules };

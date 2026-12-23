/** English source strings: importing MCP servers from other tools. */
export const mcpImport = {
  open: 'Import',
  openHint:
    'Import MCP servers from Claude Desktop, Claude Code, Cursor, VS Code, Codex, and Gemini CLI on this machine',
  title: 'Import MCP servers from other tools',
  intro:
    'Servers configured in Claude Desktop, Claude Code, Cursor, VS Code, Codex, and Gemini CLI on this machine. Secrets are saved as environment references unless you choose to copy them.',
  scanning: 'Looking for MCP servers...',
  none: 'No MCP servers were found in the configuration of other tools on this machine.',
  nothingNew: 'Nothing new to import: every server found is already in mux or cannot be imported.',
  projectDirectory: 'Project directory',
  projectDirectoryHint:
    'Optional. An absolute path on this machine whose checked-in files (.mcp.json and others) to include. Anyone who can commit to the project can change them.',
  scan: 'Look again',
  projectFile: '{{source}} project file',
  unreadable: 'Could not be read: {{error}}',
  skipped: 'Skipped',
  copySecrets: 'Copy its secrets ({{keys}})',
  import: 'Import selected',
  done: 'Imported: {{imported}}. Skipped: {{skipped}}.',
  setEnv: 'Set {{names}} in the environment so the imported servers can start.',
  reasonDuplicateName: 'mux already has a server with this name.',
  reasonDuplicateDefinition: 'mux already has a server that runs the same command or URL.',
  reasonDuplicateInScan: 'Another tool offers the same server, and that one is imported instead.',
  reasonSseUnsupported: 'It uses the legacy SSE transport, which mux does not support.',
  reasonUnknownTransport: 'It uses a transport mux does not support.',
  reasonDisabled: 'It is turned off in the tool it comes from.',
  reasonIncomplete: 'It has no name, command, or URL.',
  reasonBadUrl: 'Its URL is not an absolute http or https URL.',
};

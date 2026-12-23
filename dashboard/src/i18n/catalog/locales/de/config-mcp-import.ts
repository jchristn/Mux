/** German strings: importing MCP servers from other tools. */
export const mcpImport = {
  open: 'Importieren',
  openHint:
    'MCP-Server aus Claude Desktop, Claude Code, Cursor, VS Code, Codex und Gemini CLI auf diesem Rechner importieren',
  title: 'MCP-Server aus anderen Tools importieren',
  intro:
    'In Claude Desktop, Claude Code, Cursor, VS Code, Codex und Gemini CLI auf diesem Rechner konfigurierte Server. Geheimnisse werden als Umgebungsverweise gespeichert, sofern Sie sie nicht kopieren.',
  scanning: 'MCP-Server werden gesucht...',
  none: 'In der Konfiguration anderer Tools auf diesem Rechner wurden keine MCP-Server gefunden.',
  nothingNew:
    'Nichts Neues zu importieren: Jeder gefundene Server ist bereits in mux oder kann nicht importiert werden.',
  projectDirectory: 'Projektverzeichnis',
  projectDirectoryHint:
    'Optional. Ein absoluter Pfad auf diesem Rechner, dessen eingecheckte Dateien (.mcp.json und andere) einbezogen werden. Jeder mit Commit-Rechten am Projekt kann sie ändern.',
  scan: 'Erneut suchen',
  projectFile: 'Projektdatei von {{source}}',
  unreadable: 'Konnte nicht gelesen werden: {{error}}',
  skipped: 'Übersprungen',
  copySecrets: 'Geheimnisse kopieren ({{keys}})',
  import: 'Auswahl importieren',
  done: 'Importiert: {{imported}}. Übersprungen: {{skipped}}.',
  setEnv: 'Setzen Sie {{names}} in der Umgebung, damit die importierten Server starten können.',
  reasonDuplicateName: 'mux hat bereits einen Server mit diesem Namen.',
  reasonDuplicateDefinition: 'mux hat bereits einen Server mit demselben Befehl oder derselben URL.',
  reasonDuplicateInScan: 'Ein anderes Tool bietet denselben Server an; dieser wird stattdessen importiert.',
  reasonSseUnsupported: 'Er nutzt den veralteten SSE-Transport, den mux nicht unterstützt.',
  reasonUnknownTransport: 'Er nutzt einen Transport, den mux nicht unterstützt.',
  reasonDisabled: 'Er ist im Ursprungstool deaktiviert.',
  reasonIncomplete: 'Er hat keinen Namen, keinen Befehl und keine URL.',
  reasonBadUrl: 'Seine URL ist keine absolute http- oder https-URL.',
};

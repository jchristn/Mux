/** Spanish strings: importing MCP servers from other tools. */
export const mcpImport = {
  open: 'Importar',
  openHint:
    'Importar servidores MCP desde Claude Desktop, Claude Code, Cursor, VS Code, Codex y Gemini CLI en esta máquina',
  title: 'Importar servidores MCP desde otras herramientas',
  intro:
    'Servidores configurados en Claude Desktop, Claude Code, Cursor, VS Code, Codex y Gemini CLI en esta máquina. Los secretos se guardan como referencias de entorno salvo que decida copiarlos.',
  scanning: 'Buscando servidores MCP...',
  none: 'No se encontraron servidores MCP en la configuración de otras herramientas de esta máquina.',
  nothingNew:
    'No hay nada nuevo que importar: todos los servidores encontrados ya están en mux o no se pueden importar.',
  projectDirectory: 'Directorio del proyecto',
  projectDirectoryHint:
    'Opcional. Una ruta absoluta en esta máquina cuyos archivos versionados (.mcp.json y otros) se incluyen. Cualquiera que pueda hacer commit en el proyecto puede cambiarlos.',
  scan: 'Buscar de nuevo',
  projectFile: 'archivo de proyecto de {{source}}',
  unreadable: 'No se pudo leer: {{error}}',
  skipped: 'Omitido',
  copySecrets: 'Copiar sus secretos ({{keys}})',
  import: 'Importar selección',
  done: 'Importados: {{imported}}. Omitidos: {{skipped}}.',
  setEnv: 'Defina {{names}} en el entorno para que los servidores importados puedan iniciarse.',
  reasonDuplicateName: 'mux ya tiene un servidor con este nombre.',
  reasonDuplicateDefinition: 'mux ya tiene un servidor que ejecuta el mismo comando o URL.',
  reasonDuplicateInScan: 'Otra herramienta ofrece el mismo servidor, y se importa ese en su lugar.',
  reasonSseUnsupported: 'Usa el transporte SSE heredado, que mux no admite.',
  reasonUnknownTransport: 'Usa un transporte que mux no admite.',
  reasonDisabled: 'Está desactivado en la herramienta de origen.',
  reasonIncomplete: 'No tiene nombre, comando ni URL.',
  reasonBadUrl: 'Su URL no es una URL http o https absoluta.',
};

/** Russian strings: importing MCP servers from other tools. */
export const mcpImport = {
  open: 'Импорт',
  openHint:
    'Импортировать серверы MCP из Claude Desktop, Claude Code, Cursor, VS Code, Codex и Gemini CLI на этом компьютере',
  title: 'Импорт серверов MCP из других инструментов',
  intro:
    'Серверы, настроенные в Claude Desktop, Claude Code, Cursor, VS Code, Codex и Gemini CLI на этом компьютере. Секреты сохраняются как ссылки на переменные окружения, если вы не решите их скопировать.',
  scanning: 'Поиск серверов MCP...',
  none: 'В настройках других инструментов на этом компьютере не найдено серверов MCP.',
  nothingNew: 'Нечего импортировать: каждый найденный сервер уже есть в mux или не может быть импортирован.',
  projectDirectory: 'Каталог проекта',
  projectDirectoryHint:
    'Необязательно. Абсолютный путь на этом компьютере, чьи файлы из репозитория (.mcp.json и другие) нужно учесть. Их может изменить любой, у кого есть право коммита в проект.',
  scan: 'Искать снова',
  projectFile: 'файл проекта {{source}}',
  unreadable: 'Не удалось прочитать: {{error}}',
  skipped: 'Пропущен',
  copySecrets: 'Скопировать его секреты ({{keys}})',
  import: 'Импортировать выбранные',
  done: 'Импортировано: {{imported}}. Пропущено: {{skipped}}.',
  setEnv: 'Задайте {{names}} в окружении, чтобы импортированные серверы могли запуститься.',
  reasonDuplicateName: 'В mux уже есть сервер с таким именем.',
  reasonDuplicateDefinition: 'В mux уже есть сервер с той же командой или URL.',
  reasonDuplicateInScan: 'Другой инструмент предлагает тот же сервер, и импортируется он.',
  reasonSseUnsupported: 'Он использует устаревший транспорт SSE, который mux не поддерживает.',
  reasonUnknownTransport: 'Он использует транспорт, который mux не поддерживает.',
  reasonDisabled: 'Он отключён в исходном инструменте.',
  reasonIncomplete: 'У него нет имени, команды или URL.',
  reasonBadUrl: 'Его URL не является абсолютным URL http или https.',
};

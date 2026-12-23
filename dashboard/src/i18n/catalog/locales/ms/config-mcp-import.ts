/** Malay strings: importing MCP servers from other tools. */
export const mcpImport = {
  open: 'Import',
  openHint:
    'Import pelayan MCP daripada Claude Desktop, Claude Code, Cursor, VS Code, Codex dan Gemini CLI pada mesin ini',
  title: 'Import pelayan MCP daripada alat lain',
  intro:
    'Pelayan yang dikonfigurasikan dalam Claude Desktop, Claude Code, Cursor, VS Code, Codex dan Gemini CLI pada mesin ini. Rahsia disimpan sebagai rujukan persekitaran melainkan anda memilih untuk menyalinnya.',
  scanning: 'Mencari pelayan MCP...',
  none: 'Tiada pelayan MCP ditemui dalam konfigurasi alat lain pada mesin ini.',
  nothingNew:
    'Tiada yang baharu untuk diimport: setiap pelayan yang ditemui sudah ada dalam mux atau tidak boleh diimport.',
  projectDirectory: 'Direktori projek',
  projectDirectoryHint:
    'Pilihan. Laluan mutlak pada mesin ini yang fail daftar masuknya (.mcp.json dan lain-lain) disertakan. Sesiapa yang boleh membuat commit ke projek boleh mengubahnya.',
  scan: 'Cari semula',
  projectFile: 'fail projek {{source}}',
  unreadable: 'Tidak dapat dibaca: {{error}}',
  skipped: 'Dilangkau',
  copySecrets: 'Salin rahsianya ({{keys}})',
  import: 'Import yang dipilih',
  done: 'Diimport: {{imported}}. Dilangkau: {{skipped}}.',
  setEnv: 'Tetapkan {{names}} dalam persekitaran supaya pelayan yang diimport boleh bermula.',
  reasonDuplicateName: 'mux sudah mempunyai pelayan dengan nama ini.',
  reasonDuplicateDefinition: 'mux sudah mempunyai pelayan yang menjalankan arahan atau URL yang sama.',
  reasonDuplicateInScan: 'Alat lain menawarkan pelayan yang sama, dan pelayan itu yang diimport.',
  reasonSseUnsupported: 'Ia menggunakan pengangkutan SSE lama, yang tidak disokong oleh mux.',
  reasonUnknownTransport: 'Ia menggunakan pengangkutan yang tidak disokong oleh mux.',
  reasonDisabled: 'Ia dimatikan dalam alat asalnya.',
  reasonIncomplete: 'Ia tiada nama, arahan atau URL.',
  reasonBadUrl: 'URLnya bukan URL http atau https mutlak.',
};

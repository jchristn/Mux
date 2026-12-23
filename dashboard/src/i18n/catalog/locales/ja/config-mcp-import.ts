/** Japanese strings: importing MCP servers from other tools. */
export const mcpImport = {
  open: 'インポート',
  openHint:
    'このマシンの Claude Desktop、Claude Code、Cursor、VS Code、Codex、Gemini CLI から MCP サーバーをインポートします',
  title: '他のツールから MCP サーバーをインポート',
  intro:
    'このマシンの Claude Desktop、Claude Code、Cursor、VS Code、Codex、Gemini CLI で設定されたサーバーです。コピーを選ばない限り、シークレットは環境変数の参照として保存されます。',
  scanning: 'MCP サーバーを検索しています...',
  none: 'このマシンの他のツールの設定に MCP サーバーが見つかりませんでした。',
  nothingNew:
    '新しくインポートするものはありません。見つかったサーバーはすべて mux に登録済みか、インポートできません。',
  projectDirectory: 'プロジェクトディレクトリ',
  projectDirectoryHint:
    '任意。チェックインされたファイル (.mcp.json など) を含める、このマシン上の絶対パスです。プロジェクトにコミットできる人なら誰でも変更できます。',
  scan: '再検索',
  projectFile: '{{source}} のプロジェクトファイル',
  unreadable: '読み取れませんでした: {{error}}',
  skipped: 'スキップ',
  copySecrets: 'シークレットをコピー ({{keys}})',
  import: '選択したものをインポート',
  done: 'インポート: {{imported}}。スキップ: {{skipped}}。',
  setEnv: 'インポートしたサーバーを起動できるよう、環境に {{names}} を設定してください。',
  reasonDuplicateName: 'mux には同じ名前のサーバーがすでにあります。',
  reasonDuplicateDefinition: 'mux には同じコマンドまたは URL のサーバーがすでにあります。',
  reasonDuplicateInScan: '別のツールが同じサーバーを提供しており、そちらがインポートされます。',
  reasonSseUnsupported: 'mux が対応していない旧式の SSE トランスポートを使っています。',
  reasonUnknownTransport: 'mux が対応していないトランスポートを使っています。',
  reasonDisabled: '元のツールで無効になっています。',
  reasonIncomplete: '名前、コマンド、URL のいずれもありません。',
  reasonBadUrl: 'URL が http または https の絶対 URL ではありません。',
};

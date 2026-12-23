/** French strings: importing MCP servers from other tools. */
export const mcpImport = {
  open: 'Importer',
  openHint:
    'Importer des serveurs MCP depuis Claude Desktop, Claude Code, Cursor, VS Code, Codex et Gemini CLI sur cette machine',
  title: "Importer des serveurs MCP depuis d'autres outils",
  intro:
    "Serveurs configurés dans Claude Desktop, Claude Code, Cursor, VS Code, Codex et Gemini CLI sur cette machine. Les secrets sont enregistrés comme références d'environnement, sauf si vous choisissez de les copier.",
  scanning: 'Recherche de serveurs MCP...',
  none: "Aucun serveur MCP n'a été trouvé dans la configuration des autres outils de cette machine.",
  nothingNew: 'Rien de nouveau à importer : chaque serveur trouvé est déjà dans mux ou ne peut pas être importé.',
  projectDirectory: 'Répertoire du projet',
  projectDirectoryHint:
    'Facultatif. Un chemin absolu sur cette machine dont les fichiers versionnés (.mcp.json et autres) sont inclus. Toute personne pouvant committer dans le projet peut les modifier.',
  scan: 'Chercher à nouveau',
  projectFile: 'fichier de projet {{source}}',
  unreadable: 'Lecture impossible : {{error}}',
  skipped: 'Ignoré',
  copySecrets: 'Copier ses secrets ({{keys}})',
  import: 'Importer la sélection',
  done: 'Importés : {{imported}}. Ignorés : {{skipped}}.',
  setEnv: "Définissez {{names}} dans l'environnement pour que les serveurs importés puissent démarrer.",
  reasonDuplicateName: 'mux a déjà un serveur portant ce nom.',
  reasonDuplicateDefinition: 'mux a déjà un serveur qui exécute la même commande ou URL.',
  reasonDuplicateInScan: "Un autre outil propose le même serveur, et c'est celui-là qui est importé.",
  reasonSseUnsupported: "Il utilise l'ancien transport SSE, que mux ne prend pas en charge.",
  reasonUnknownTransport: 'Il utilise un transport que mux ne prend pas en charge.',
  reasonDisabled: "Il est désactivé dans l'outil d'origine.",
  reasonIncomplete: "Il n'a ni nom, ni commande, ni URL.",
  reasonBadUrl: "Son URL n'est pas une URL http ou https absolue.",
};

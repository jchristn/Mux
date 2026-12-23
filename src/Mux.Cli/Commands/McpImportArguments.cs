namespace Mux.Cli.Commands
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// The parsed arguments of <c>mux mcp import</c>.
    /// </summary>
    public sealed class McpImportArguments
    {
        #region Private-Members

        private List<string> _Sources = new List<string>();
        private List<string> _IncludeSecrets = new List<string>();

        #endregion

        #region Public-Members

        /// <summary>
        /// Sources named with <c>--source</c> (repeatable; comma-separated lists also work). Never null.
        /// </summary>
        public List<string> Sources
        {
            get => _Sources;
            set => _Sources = value ?? new List<string>();
        }

        /// <summary>
        /// Server ids named with <c>--include-secrets</c>, or <c>all</c>. Never null.
        /// </summary>
        public List<string> IncludeSecrets
        {
            get => _IncludeSecrets;
            set => _IncludeSecrets = value ?? new List<string>();
        }

        /// <summary>
        /// <c>--all</c>: import from every user file that has new servers, without asking.
        /// </summary>
        public bool All { get; set; }

        /// <summary>
        /// <c>--project</c>: with <c>--all</c>, also import from the project's files.
        /// </summary>
        public bool Project { get; set; }

        /// <summary>
        /// <c>--dry-run</c>: show what would be imported; save and remember nothing.
        /// </summary>
        public bool DryRun { get; set; }

        /// <summary>
        /// <c>--list</c>: show what was found and stop.
        /// </summary>
        public bool List { get; set; }

        /// <summary>
        /// <c>--forget</c>: forget remembered answers (for the named sources, or all), so mux asks again.
        /// </summary>
        public bool Forget { get; set; }

        /// <summary>
        /// <c>--cwd</c>: the project directory whose files to offer. Defaults to the current directory.
        /// </summary>
        public string? WorkingDirectory { get; set; }

        /// <summary>
        /// <c>--output-format json</c>: print one JSON object and never prompt.
        /// </summary>
        public bool Json { get; set; }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Parses the arguments after <c>mux mcp import</c>.
        /// </summary>
        /// <param name="args">The arguments. Must not be null.</param>
        /// <param name="parsed">The result when parsing succeeds.</param>
        /// <param name="error">The unknown or incomplete argument when parsing fails; otherwise empty.</param>
        /// <returns>True when every argument is understood.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="args"/> is null.</exception>
        public static bool TryParse(string[] args, out McpImportArguments parsed, out string error)
        {
            if (args == null) throw new ArgumentNullException(nameof(args));
            parsed = new McpImportArguments();
            error = string.Empty;
            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i];
                switch (arg)
                {
                    case "--source":
                    case "-s":
                        if (!TryValue(args, ref i, out string source)) { error = arg; return false; }
                        AddList(parsed.Sources, source);
                        break;
                    case "--include-secrets":
                        if (!TryValue(args, ref i, out string secret)) { error = arg; return false; }
                        AddList(parsed.IncludeSecrets, secret);
                        break;
                    case "--cwd":
                        if (!TryValue(args, ref i, out string cwd)) { error = arg; return false; }
                        parsed.WorkingDirectory = cwd;
                        break;
                    case "--output-format":
                        if (!TryValue(args, ref i, out string format)) { error = arg; return false; }
                        if (string.Equals(format, "json", StringComparison.OrdinalIgnoreCase)) parsed.Json = true;
                        else if (!string.Equals(format, "text", StringComparison.OrdinalIgnoreCase)) { error = arg + " " + format; return false; }
                        break;
                    case "--all": parsed.All = true; break;
                    case "--project": parsed.Project = true; break;
                    case "--dry-run": parsed.DryRun = true; break;
                    case "--list": parsed.List = true; break;
                    case "--forget": parsed.Forget = true; break;
                    default:
                        error = arg;
                        return false;
                }
            }

            return true;
        }

        #endregion

        #region Private-Methods

        private static bool TryValue(string[] args, ref int i, out string value)
        {
            value = string.Empty;
            if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal)) return false;
            value = args[++i];
            return true;
        }

        private static void AddList(List<string> into, string value)
        {
            foreach (string part in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                into.Add(part);
            }
        }

        #endregion
    }
}

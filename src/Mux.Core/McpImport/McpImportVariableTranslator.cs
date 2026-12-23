namespace Mux.Core.McpImport
{
    using System;
    using System.Collections.Generic;
    using System.Text;
    using System.Text.RegularExpressions;

    /// <summary>
    /// Rewrites the variable syntax of other MCP clients into what mux expands: <c>${env:VAR}</c> and
    /// <c>${VAR:-default}</c> become <c>${VAR}</c>, <c>${userHome}</c> becomes the home directory,
    /// <c>${workspaceFolder}</c> becomes the project directory in project files, and a VS Code prompt
    /// (<c>${input:id}</c>) becomes an environment reference named after the input.
    /// <para>Thread safety: stateless.</para>
    /// </summary>
    public static class McpImportVariableTranslator
    {
        #region Private-Members

        private static readonly Regex _Variable = new Regex(@"\$\{([^}]*)\}", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex _Identifier = new Regex(@"^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

        #endregion

        #region Public-Methods

        /// <summary>
        /// Translates the variables in one value.
        /// </summary>
        /// <param name="value">The value. Null becomes empty.</param>
        /// <param name="environment">The scan's directories. Must not be null.</param>
        /// <param name="scope">The scope of the file the value came from.</param>
        /// <param name="warnings">Receives a note for each translation that changes meaning. Must not be null.</param>
        /// <returns>The translated value. Never null.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="environment"/> or <paramref name="warnings"/> is null.</exception>
        public static string Translate(string? value, McpImportEnvironment environment, McpImportScopeEnum scope, List<string> warnings)
        {
            if (environment == null) throw new ArgumentNullException(nameof(environment));
            if (warnings == null) throw new ArgumentNullException(nameof(warnings));
            if (string.IsNullOrEmpty(value)) return string.Empty;
            return _Variable.Replace(value!, (Match m) => Replace(m.Groups[1].Value.Trim(), m.Value, environment, scope, warnings));
        }

        /// <summary>
        /// An environment variable name built from free text: upper case, with every other character turned into
        /// <c>_</c>, and a leading <c>_</c> when it would start with a digit.
        /// </summary>
        /// <param name="text">The text. Null or blank becomes <c>VALUE</c>.</param>
        /// <returns>The name. Never null or blank.</returns>
        public static string ToVariableName(string? text)
        {
            if (string.IsNullOrWhiteSpace(text)) return "VALUE";
            StringBuilder sb = new StringBuilder();
            foreach (char c in text!.Trim())
            {
                sb.Append(char.IsLetterOrDigit(c) && c < 128 ? char.ToUpperInvariant(c) : '_');
            }

            string name = Regex.Replace(sb.ToString(), "_+", "_").Trim('_');
            if (name.Length == 0) return "VALUE";
            return char.IsDigit(name[0]) ? "_" + name : name;
        }

        #endregion

        #region Private-Methods

        private static string Replace(string inner, string original, McpImportEnvironment environment, McpImportScopeEnum scope, List<string> warnings)
        {
            if (inner.StartsWith("env:", StringComparison.OrdinalIgnoreCase))
            {
                string name = inner.Substring(4).Trim();
                return _Identifier.IsMatch(name) ? "${" + name + "}" : original;
            }

            if (inner.StartsWith("input:", StringComparison.OrdinalIgnoreCase))
            {
                string name = ToVariableName(inner.Substring(6));
                AddOnce(warnings, "A value asked for at startup (" + original + ") now reads the environment variable " + name + "; set it before starting mux.");
                return "${" + name + "}";
            }

            int fallback = inner.IndexOf(":-", StringComparison.Ordinal);
            if (fallback > 0 && _Identifier.IsMatch(inner.Substring(0, fallback)))
            {
                string name = inner.Substring(0, fallback);
                AddOnce(warnings, "The default value of " + name + " (" + original + ") is not imported; mux reads " + name + " from the environment.");
                return "${" + name + "}";
            }

            switch (inner)
            {
                case "userHome":
                    return environment.HomeDirectory;
                case "pathSeparator":
                case "/":
                    return environment.Platform == McpImportPlatformEnum.Windows ? "\\" : "/";
                case "workspaceFolder":
                case "workspaceRoot":
                    if (scope == McpImportScopeEnum.Project && environment.ProjectDirectory != null) return environment.ProjectDirectory;
                    AddOnce(warnings, original + " has no meaning outside a project and was kept as written.");
                    return original;
                default:
                    if (!_Identifier.IsMatch(inner)) AddOnce(warnings, original + " is not a variable mux expands and was kept as written.");
                    return original;
            }
        }

        private static void AddOnce(List<string> warnings, string warning)
        {
            if (!warnings.Contains(warning)) warnings.Add(warning);
        }

        #endregion
    }
}

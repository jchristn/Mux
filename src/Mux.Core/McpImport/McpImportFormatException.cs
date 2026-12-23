namespace Mux.Core.McpImport
{
    using System;

    /// <summary>
    /// Thrown when another tool's MCP configuration file cannot be parsed (invalid JSON, JSONC, or TOML, or a
    /// document of the wrong shape). The message names the problem and, when known, the line it is on.
    /// </summary>
    public sealed class McpImportFormatException : FormatException
    {
        #region Public-Members

        /// <summary>
        /// The 1-based line the problem was found on, or 0 when unknown.
        /// </summary>
        public int Line { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="McpImportFormatException"/> class.
        /// </summary>
        /// <param name="message">What is wrong. Must not be null.</param>
        /// <param name="line">The 1-based line, or 0 when unknown.</param>
        public McpImportFormatException(string message, int line = 0)
            : base(line > 0 ? message + " (line " + line + ")" : message)
        {
            Line = line < 0 ? 0 : line;
        }

        /// <summary>
        /// Initializes a new instance of the <see cref="McpImportFormatException"/> class with an inner exception.
        /// </summary>
        /// <param name="message">What is wrong. Must not be null.</param>
        /// <param name="inner">The underlying parser error.</param>
        public McpImportFormatException(string message, Exception inner)
            : base(message, inner)
        {
            Line = 0;
        }

        #endregion
    }
}

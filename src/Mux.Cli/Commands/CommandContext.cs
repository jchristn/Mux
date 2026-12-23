namespace Mux.Cli.Commands
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Minimal command context used by mux's local command dispatcher.
    /// </summary>
    public sealed class CommandContext
    {
        /// <summary>
        /// Initializes a new instance of the <see cref="CommandContext"/> class.
        /// </summary>
        /// <param name="commandName">The command name being executed.</param>
        /// <param name="arguments">The original command-line arguments.</param>
        public CommandContext(string commandName, string[] arguments)
        {
            CommandName = commandName ?? string.Empty;
            Arguments = arguments ?? Array.Empty<string>();
        }

        /// <summary>
        /// The command name being executed.
        /// </summary>
        public string CommandName { get; }

        /// <summary>
        /// The original command-line arguments.
        /// </summary>
        public string[] Arguments { get; }
    }
}

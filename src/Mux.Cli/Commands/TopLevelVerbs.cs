namespace Mux.Cli.Commands
{
    using System;
    using System.Linq;

    /// <summary>
    /// The top-level verbs that run without the interactive shell, the agent, or settings resolution:
    /// <c>mux agent</c>, <c>mux cloud</c>, and <c>mux update</c>.
    /// </summary>
    public static class TopLevelVerbs
    {
        #region Public-Methods

        /// <summary>
        /// True when the first argument is one of these verbs.
        /// </summary>
        /// <param name="args">The command-line arguments. Required.</param>
        /// <returns>True when handled here.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="args"/> is null.</exception>
        public static bool Handles(string[] args)
        {
            ArgumentNullException.ThrowIfNull(args);
            if (args.Length == 0) return false;
            string verb = args[0];
            return string.Equals(verb, "agent", StringComparison.OrdinalIgnoreCase)
                || string.Equals(verb, "cloud", StringComparison.OrdinalIgnoreCase)
                || string.Equals(verb, "update", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Run the verb when the first argument is one of these.
        /// </summary>
        /// <param name="args">The command-line arguments. Required.</param>
        /// <param name="exitCode">The verb's exit code, or 0 when not handled.</param>
        /// <returns>True when a verb ran.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="args"/> is null.</exception>
        public static bool TryRun(string[] args, out int exitCode)
        {
            exitCode = 0;
            if (!Handles(args)) return false;
            string[] rest = args.Skip(1).ToArray();
            string verb = args[0].ToLowerInvariant();
            if (verb == "agent") exitCode = AgentCommand.Run(rest, Console.Out, Console.Error);
            else if (verb == "cloud") exitCode = CloudCommand.Run(rest, Console.In, Console.Out, Console.Error);
            else exitCode = UpdateCommand.Run(rest, Console.Out, Console.Error);
            return true;
        }

        #endregion
    }
}

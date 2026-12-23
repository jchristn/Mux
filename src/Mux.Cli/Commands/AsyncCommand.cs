namespace Mux.Cli.Commands
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Base type for asynchronous mux commands.
    /// </summary>
    /// <typeparam name="TSettings">The command settings type.</typeparam>
    public abstract class AsyncCommand<TSettings>
        where TSettings : CommandSettings
    {
        /// <summary>
        /// Executes the command.
        /// </summary>
        /// <param name="context">The command context.</param>
        /// <param name="settings">The command settings.</param>
        /// <param name="cancellationToken">A cancellation token.</param>
        /// <returns>The process exit code.</returns>
        public abstract Task<int> ExecuteAsync(CommandContext context, TSettings settings, CancellationToken cancellationToken);
    }
}

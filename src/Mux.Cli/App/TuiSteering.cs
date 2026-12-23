namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Jobs;
    using Mux.Localization;

    /// <summary>
    /// Steering in the terminal: Ctrl+Enter (the rebindable <c>mux.steer</c> command) or <c>/steer &lt;text&gt;</c>
    /// sends a message into the running turn instead of queueing it. The message reaches the model before its next
    /// step. With no turn running the message runs as a normal prompt, and messages the turn ends before delivering
    /// go to the front of the queue.
    /// <para>Thread safety: <see cref="SendComposerText"/> and <see cref="SteerOrRun"/> run on the UI thread;
    /// <see cref="TakeUndelivered"/> may run on any thread.</para>
    /// </summary>
    internal sealed class TuiSteering
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly TuiContext _Context;
        private readonly TuiControllers _Controllers;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="shell">The shell. Must not be null.</param>
        /// <param name="context">The shared state. Must not be null.</param>
        /// <param name="controllers">The shell's collaborators. Must not be null.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        internal TuiSteering(ITuiShell shell, TuiContext context, TuiControllers controllers)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _Context = context ?? throw new ArgumentNullException(nameof(context));
            _Controllers = controllers ?? throw new ArgumentNullException(nameof(controllers));
        }

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Sends the composer's text as steering (the <c>mux.steer</c> key). A slash command is routed as if Enter
        /// were pressed. Blank text does nothing.
        /// </summary>
        internal void SendComposerText()
        {
            string text = _Context.Composer.Text;
            if (string.IsNullOrWhiteSpace(text)) return;
            _Context.Composer.Text = string.Empty;
            _Shell.RefreshComposerLayout();
            _Context.PromptHistory.Add(text);

            if (text.TrimStart().StartsWith("/", StringComparison.Ordinal))
            {
                _Controllers.Composer.RouteSlash(text.TrimStart());
                return;
            }

            SteerOrRun(text);
        }

        /// <summary>
        /// Sends <paramref name="text"/> into the running turn, or runs it as a prompt when no turn is running or
        /// the turn just ended.
        /// </summary>
        /// <param name="text">The message. Blank shows the usage line.</param>
        internal void SteerOrRun(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                _Shell.WriteNotice(Loc.T("tui.steer.usage"));
                return;
            }

            if (text.Trim().Length > SteeringInbox.MaxMessageLength)
            {
                _Shell.WriteNotice(Loc.T("tui.steer.tooLong", SteeringInbox.MaxMessageLength));
                return;
            }

            Job? job;
            lock (_Shell.Sync)
            {
                job = _Context.TurnInFlight ? _Context.ActiveJob : null;
            }

            if (job == null)
            {
                _Controllers.Turns.EnqueueOrRun(text);
                return;
            }

            SteeringPostResultEnum result = job.Steering.TryPost(text, "tui", out SteeringMessage? _);
            if (result == SteeringPostResultEnum.Accepted)
            {
                _Shell.WriteNotice(Loc.T("tui.steer.sent"));
            }
            else if (result == SteeringPostResultEnum.Full)
            {
                _Shell.WriteNotice(Loc.T("tui.steer.full", SteeringInbox.MaxPending));
                return;
            }
            else
            {
                _Controllers.Turns.EnqueueOrRun(text);
                return;
            }

            _Shell.RefreshSidebar();
        }

        /// <summary>
        /// Closes the finished job's inbox and returns the messages it never delivered, oldest first, for the
        /// caller to put at the front of the queue.
        /// </summary>
        /// <param name="job">The job whose turn ended. Null returns an empty list.</param>
        /// <returns>The undelivered texts. Never null.</returns>
        internal static List<string> TakeUndelivered(Job? job)
        {
            List<string> texts = new List<string>();
            if (job == null) return texts;
            foreach (SteeringMessage message in job.Steering.Close()) texts.Add(message.Text);
            return texts;
        }

        #endregion
    }
}

namespace Mux.Cli.App
{
    using System;
    using System.Collections.Generic;
    using System.Threading.Tasks;
    using Mux.Localization;
    using TUIKit.Content;
    using TUIKit.Modals;
    using TUIKit.Widgets;

    /// <summary>
    /// The command menu (F1), which lists the catalog and runs the chosen command, and the exit confirmation.
    /// </summary>
    internal sealed class TuiCommandMenu
    {
        #region Private-Members

        private readonly ITuiShell _Shell;
        private readonly TuiContext _Context;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="TuiCommandMenu"/> class.
        /// </summary>
        /// <param name="shell">The shell surface. Must not be null.</param>
        /// <param name="context">The state shared by the shell and its collaborators. Must not be null.</param>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        internal TuiCommandMenu(ITuiShell shell, TuiContext context)
        {
            _Shell = shell ?? throw new ArgumentNullException(nameof(shell));
            _Context = context ?? throw new ArgumentNullException(nameof(context));
        }

        #endregion

        #region Internal-Members

        /// <summary>
        /// Opens the command menu.
        /// </summary>
        internal void OpenCommandMenu()
        {
            List<CommandDescriptor> commands = new List<CommandDescriptor>();
            List<IReadOnlyList<string>> rows = new List<IReadOnlyList<string>>();
            foreach (CommandDescriptor descriptor in _Context.Catalog.Commands)
            {
                // The menu-openers (F1 / help) would just reopen the menu from within itself, so omit them.
                if (string.Equals(descriptor.Id, "mux.menu", StringComparison.Ordinal)
                    || string.Equals(descriptor.Id, "mux.help", StringComparison.Ordinal))
                {
                    continue;
                }

                commands.Add(descriptor);
                string chord = string.IsNullOrEmpty(descriptor.Chord) ? string.Empty : descriptor.Chord;
                string alias = descriptor.SlashAliases.Count > 0
                    ? "/" + string.Join(" /", descriptor.SlashAliases)
                    : string.Empty;
                rows.Add(new[] { descriptor.Title, chord, alias });
            }

            if (commands.Count == 0)
            {
                return;
            }

            // Align the title / chord / slash columns each on a single vertical axis across every row.
            IReadOnlyList<string> labels = ColumnFormatter.Format(rows, 2);

            // Size the modal to the widest formatted row so the aligned title / chord / slash columns are
            // never clipped (long command titles used to overrun a fixed width). The modal clamps this down
            // to the terminal width when it renders, so an over-wide value is safe on a narrow terminal.
            int commandMenuWidth = 46;
            foreach (string label in labels)
            {
                if (label.Length > commandMenuWidth)
                {
                    commandMenuWidth = label.Length;
                }
            }

            commandMenuWidth += 2; // a little breathing room inside the box
            WideSelectModal modal = new WideSelectModal(Loc.T("tui.app.commandMenuTitle"), labels, commandMenuWidth);
            _Shell.App.Modals.Push(modal);
            _ = ResolveCommandMenuAsync(modal, commands);
        }

        /// <summary>
        /// Asks the user to confirm exiting.
        /// </summary>
        internal void RequestQuit()
        {
            MessageModal modal = new MessageModal(
                string.Empty,
                TuiPresentation.CenterMessage(Loc.T("tui.app.exitConfirm")),
                new List<string> { Loc.T("tui.app.exit"), Loc.T("tui.app.cancel") });
            _Shell.App.Modals.Push(modal);
            _ = ResolveQuitAsync(modal);
        }

        #endregion

        #region Private-Methods

        private async Task ResolveCommandMenuAsync(WideSelectModal modal, List<CommandDescriptor> commands)
        {
            object? result = await modal.Completion.ConfigureAwait(false);
            int index = result is int value ? value : -1;
            if (index >= 0 && index < commands.Count)
            {
                commands[index].Handler();
            }
        }

        private async Task ResolveQuitAsync(MessageModal modal)
        {
            object? result = await modal.Completion.ConfigureAwait(false);
            if (result is int index && index == 0)
            {
                _Shell.App.RequestStop();
            }
        }

        #endregion
    }
}

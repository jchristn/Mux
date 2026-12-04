namespace Mux.Desktop.Services
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// The save step shared by the desktop configuration windows (prompts, subagents, MCP servers, plugins, search
    /// providers, pricing, keybindings): run one per-record mutation and return what the window should show next. When
    /// the mutation fails (a name is taken, the record was deleted elsewhere, the file does not parse) the stored state
    /// is reloaded instead, so the window shows what is on disk rather than its own unsaved edit.
    /// <para>Thread safety: stateless; safe for concurrent use.</para>
    /// </summary>
    public static class DesktopConfigEdit
    {
        #region Public-Methods

        /// <summary>
        /// Run a mutation and return the state as saved, or as stored when the mutation fails.
        /// </summary>
        /// <typeparam name="T">The state type (a record list or an entry map).</typeparam>
        /// <param name="mutation">The mutation; returns the state as saved.</param>
        /// <param name="reload">Loads the state as stored.</param>
        /// <returns>The state to show, or null when neither the mutation nor the reload succeeded (keep what is shown).</returns>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public static T? Apply<T>(Func<T> mutation, Func<T> reload) where T : class
        {
            if (mutation == null) throw new ArgumentNullException(nameof(mutation));
            if (reload == null) throw new ArgumentNullException(nameof(reload));
            try
            {
                return mutation();
            }
            catch (Exception)
            {
                return Reload(reload);
            }
        }

        /// <summary>
        /// Load the state as stored, or null when it cannot be read (the file does not parse).
        /// </summary>
        /// <typeparam name="T">The state type.</typeparam>
        /// <param name="reload">Loads the state as stored.</param>
        /// <returns>The state, or null.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="reload"/> is null.</exception>
        public static T? Reload<T>(Func<T> reload) where T : class
        {
            if (reload == null) throw new ArgumentNullException(nameof(reload));
            try
            {
                return reload();
            }
            catch (Exception)
            {
                return null;
            }
        }

        /// <summary>
        /// Replace the contents of a shown list with a new state, when there is one.
        /// </summary>
        /// <typeparam name="TItem">The item type.</typeparam>
        /// <param name="shown">The list the window shows.</param>
        /// <param name="state">The new state, or null to keep what is shown.</param>
        /// <exception cref="ArgumentNullException"><paramref name="shown"/> is null.</exception>
        public static void Show<TItem>(List<TItem> shown, List<TItem>? state)
        {
            if (shown == null) throw new ArgumentNullException(nameof(shown));
            if (state == null || ReferenceEquals(shown, state)) return;
            shown.Clear();
            shown.AddRange(state);
        }

        #endregion
    }
}

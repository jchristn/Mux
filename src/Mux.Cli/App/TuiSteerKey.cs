namespace Mux.Cli.App
{
    using System;
    using TUIKit.Input;

    /// <summary>
    /// The steer key: the chord bound to the <c>mux.steer</c> command (Ctrl+Enter by default, rebindable in
    /// <c>keybindings.json</c>). Terminals that do not report modifiers on Enter send a plain Enter instead, which
    /// queues; <c>/steer &lt;text&gt;</c> works in every terminal.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    internal static class TuiSteerKey
    {
        #region Internal-Members

        /// <summary>The command id, as used in <c>keybindings.json</c>.</summary>
        internal const string CommandId = "mux.steer";

        /// <summary>The built-in chord.</summary>
        internal const string DefaultChord = "ctrl+enter";

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Whether <paramref name="key"/> is the chord currently bound to <c>mux.steer</c>. An unbound command or an
        /// unparseable chord never matches.
        /// </summary>
        /// <param name="catalog">The command catalog after keybinding overrides. Null never matches.</param>
        /// <param name="key">The key event.</param>
        /// <returns>True when the key is the steer chord.</returns>
        internal static bool Matches(MuxCommandCatalog? catalog, KeyEvent key)
        {
            string? chord = catalog?.Find(CommandId)?.Chord;
            if (string.IsNullOrWhiteSpace(chord)) return false;
            try
            {
                return KeyChord.Parse(chord).Equals(KeyChord.FromKeyEvent(key));
            }
            catch (Exception)
            {
                return false;
            }
        }

        #endregion
    }
}

namespace Mux.Core.Startup
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// One tray agent menu entry, independent of the UI toolkit so the menu's contents can be tested without one.
    /// Instances are immutable once built and safe to read from any thread.
    /// </summary>
    public sealed class TrayMenuEntry
    {
        #region Public-Members

        /// <summary>The entry kind. Default <see cref="TrayMenuEntryKindEnum.Item"/>.</summary>
        public TrayMenuEntryKindEnum Kind { get; private set; } = TrayMenuEntryKindEnum.Item;

        /// <summary>The displayed text. Empty for a separator; never null.</summary>
        public string Header { get; private set; } = String.Empty;

        /// <summary>The command run when clicked. <see cref="TrayCommandEnum.None"/> for labels, separators, and submenus.</summary>
        public TrayCommandEnum Command { get; private set; } = TrayCommandEnum.None;

        /// <summary>The command's argument, such as the URL for <see cref="TrayCommandEnum.OpenUrl"/>. Never null.</summary>
        public string Argument { get; private set; } = String.Empty;

        /// <summary>Whether the entry can be clicked. False for labels.</summary>
        public bool IsEnabled { get; private set; } = true;

        /// <summary>The submenu's entries; empty for anything but a submenu. Never null.</summary>
        public IReadOnlyList<TrayMenuEntry> Children { get; private set; } = new List<TrayMenuEntry>();

        #endregion

        #region Public-Methods

        /// <summary>
        /// Create a clickable item.
        /// </summary>
        /// <param name="header">The text. Required.</param>
        /// <param name="command">The command.</param>
        /// <param name="argument">The command's argument; null is stored as empty.</param>
        /// <returns>The entry.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="header"/> is null.</exception>
        public static TrayMenuEntry Item(string header, TrayCommandEnum command, string? argument = null)
        {
            ArgumentNullException.ThrowIfNull(header);
            return new TrayMenuEntry { Header = header, Command = command, Argument = argument ?? String.Empty };
        }

        /// <summary>
        /// Create a disabled label.
        /// </summary>
        /// <param name="header">The text. Required.</param>
        /// <returns>The entry.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="header"/> is null.</exception>
        public static TrayMenuEntry Label(string header)
        {
            ArgumentNullException.ThrowIfNull(header);
            return new TrayMenuEntry { Header = header, IsEnabled = false };
        }

        /// <summary>
        /// Create a separator.
        /// </summary>
        /// <returns>The entry.</returns>
        public static TrayMenuEntry Separator()
        {
            return new TrayMenuEntry { Kind = TrayMenuEntryKindEnum.Separator };
        }

        /// <summary>
        /// Create a submenu.
        /// </summary>
        /// <param name="header">The text. Required.</param>
        /// <param name="children">The entries. Required.</param>
        /// <returns>The entry.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="header"/> or <paramref name="children"/> is null.</exception>
        public static TrayMenuEntry Submenu(string header, IEnumerable<TrayMenuEntry> children)
        {
            ArgumentNullException.ThrowIfNull(header);
            ArgumentNullException.ThrowIfNull(children);
            return new TrayMenuEntry { Kind = TrayMenuEntryKindEnum.Submenu, Header = header, Children = new List<TrayMenuEntry>(children) };
        }

        #endregion
    }
}

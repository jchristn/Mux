namespace Mux.Core.Startup
{
    /// <summary>
    /// The kind of a tray agent menu entry.
    /// </summary>
    public enum TrayMenuEntryKindEnum
    {
        /// <summary>A clickable item, or a disabled label.</summary>
        Item,

        /// <summary>A separator line.</summary>
        Separator,

        /// <summary>A submenu.</summary>
        Submenu
    }
}

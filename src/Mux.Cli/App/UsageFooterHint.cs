namespace Mux.Cli.App
{
    using System;

    /// <summary>
    /// One key hint of the usage charts footer: its wordings from longest to shortest, and how important it is. Immutable.
    /// </summary>
    internal sealed class UsageFooterHint
    {
        #region Internal-Members

        /// <summary>The priority: 0 is never dropped, and higher numbers are shortened and dropped first.</summary>
        internal int Priority { get; }

        /// <summary>The wordings, longest first; at least one.</summary>
        internal string[] Forms { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="UsageFooterHint"/> class.
        /// </summary>
        /// <param name="priority">The priority: 0 is never dropped, and higher numbers are shortened and dropped first.</param>
        /// <param name="forms">The wordings, longest first; at least one.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="forms"/> is null.</exception>
        internal UsageFooterHint(int priority, string[] forms)
        {
            Priority = priority;
            Forms = forms ?? throw new ArgumentNullException(nameof(forms));
        }

        #endregion
    }
}

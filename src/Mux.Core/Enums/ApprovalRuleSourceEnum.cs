namespace Mux.Core.Enums
{
    /// <summary>
    /// Where an approval rule was loaded from.
    /// </summary>
    public enum ApprovalRuleSourceEnum
    {
        /// <summary>The user's <c>settings.json</c> in the configuration directory.</summary>
        User = 0,

        /// <summary>The project's <c>.mux/settings.json</c>.</summary>
        Project = 1,

        /// <summary>Supplied in code (tests and embedders) or granted during the current run.</summary>
        Session = 2
    }
}

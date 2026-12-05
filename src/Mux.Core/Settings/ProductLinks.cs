namespace Mux.Core.Settings
{
    /// <summary>
    /// Web addresses the tray agent, the desktop app's Help menu, and the About windows link to, kept in one place so
    /// every surface opens the same pages. Thread safe: every member is a constant.
    /// </summary>
    public static class ProductLinks
    {
        #region Public-Members

        /// <summary>The source repository on GitHub.</summary>
        public const string RepositoryUrl = "https://github.com/jchristn/Mux";

        /// <summary>The documentation: the repository's README.</summary>
        public const string DocumentationUrl = RepositoryUrl + "#readme";

        /// <summary>The changelog on the default branch.</summary>
        public const string ChangelogUrl = RepositoryUrl + "/blob/main/CHANGELOG.md";

        /// <summary>A new GitHub issue.</summary>
        public const string NewIssueUrl = RepositoryUrl + "/issues/new";

        /// <summary>The invitation to the community Discord server.</summary>
        public const string DiscordUrl = "https://discord.gg/tRAN8HgvK5";

        #endregion
    }
}

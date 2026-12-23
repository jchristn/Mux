namespace Mux.Cli.Commands
{
    using System;

    /// <summary>
    /// The two prompts a prompt profile resolves to: the system prompt with its placeholders filled, and the
    /// compaction system prompt. Immutable, so safe to share between threads.
    /// </summary>
    public sealed class ProfilePrompts
    {
        #region Public-Members

        /// <summary>
        /// The substituted system prompt. Never null.
        /// </summary>
        public string SystemPrompt { get; }

        /// <summary>
        /// The compaction system prompt: the profile's own, or the default when the profile leaves it blank. Never null.
        /// </summary>
        public string CompactionSystemPrompt { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Create the pair.
        /// </summary>
        /// <param name="systemPrompt">The substituted system prompt.</param>
        /// <param name="compactionSystemPrompt">The compaction system prompt.</param>
        /// <exception cref="ArgumentNullException">Thrown when either prompt is null.</exception>
        public ProfilePrompts(string systemPrompt, string compactionSystemPrompt)
        {
            SystemPrompt = systemPrompt ?? throw new ArgumentNullException(nameof(systemPrompt));
            CompactionSystemPrompt = compactionSystemPrompt ?? throw new ArgumentNullException(nameof(compactionSystemPrompt));
        }

        #endregion
    }
}

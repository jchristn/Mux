namespace Mux.Core.Settings
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.ConfigRecords;
    using Mux.Core.Models;

    /// <summary>
    /// Reads and writes <c>prompts.json</c> under <c>prompts.lock</c>: the switchable prompt profiles (exactly one
    /// active, each with a <c>prm_</c> id) and the operational prompt overrides (catalog key to override text). Also
    /// resolves the system prompt from its sources. A file that does not parse loads as empty but is never overwritten.
    /// Change profiles through <see cref="PromptProfileMutations"/> and overrides through <see cref="SetOperational"/>.
    /// <para>Thread safety: see <see cref="ConfigRecordStore{TDocument, TRecord}"/>.</para>
    /// </summary>
    public sealed class PromptStore : ConfigRecordStore<PromptsFile, PromptProfile>
    {
        #region Public-Members

        /// <summary>The file name inside the configuration directory.</summary>
        public const string FileName = "prompts.json";

        /// <summary>The name of the optional system prompt file inside the configuration directory.</summary>
        public const string SystemPromptFileName = "system-prompt.md";

        /// <inheritdoc/>
        public override string IdPrefix => Constants.PromptProfileIdPrefix;

        /// <inheritdoc/>
        public override string RecordKind => "prompt profile";

        #endregion

        #region Protected-Members

        /// <inheritdoc/>
        protected override string DocumentFileName => FileName;

        /// <inheritdoc/>
        protected override string ChangeDescription => "the prompt change";

        /// <inheritdoc/>
        protected override IReadOnlyList<string> RecordsPath => _RecordsPath;

        /// <inheritdoc/>
        protected override bool TolerateUnreadableFile => true;

        #endregion

        #region Private-Members

        private static readonly string[] _RecordsPath = new string[] { "prompts" };

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Bind the store to a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        public PromptStore(string configDirectory) : base(configDirectory)
        {
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Replace the prompt profiles. Exactly one profile is normalized to active (the first, if none or several are
        /// marked); the list passed in is updated the same way, in place. The operational overrides are preserved.
        /// </summary>
        /// <param name="records">The profiles to persist.</param>
        /// <returns>The profiles as saved.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="records"/> is null.</exception>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        public override List<PromptProfile> Save(List<PromptProfile> records)
        {
            if (records == null) throw new ArgumentNullException(nameof(records));
            NormalizeActiveProfile(records);
            return base.Save(records);
        }

        /// <summary>
        /// Replace the prompt profiles (see <see cref="Save"/>).
        /// </summary>
        /// <param name="records">The profiles to persist.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The profiles as saved.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="records"/> is null.</exception>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public override Task<List<PromptProfile>> SaveAsync(List<PromptProfile> records, CancellationToken token)
        {
            if (records == null) throw new ArgumentNullException(nameof(records));
            NormalizeActiveProfile(records);
            return base.SaveAsync(records, token);
        }

        /// <summary>
        /// Load the operational prompt overrides.
        /// </summary>
        /// <returns>The overrides (ordinal keys); empty when none are stored or the file does not parse.</returns>
        public Dictionary<string, string> LoadOperational()
        {
            try
            {
                return CopyOperational(ReadDocument().Operational);
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException)
            {
                return CopyOperational(null);
            }
        }

        /// <summary>
        /// Load the operational prompt overrides.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The overrides (ordinal keys); empty when none are stored or the file does not parse.</returns>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task<Dictionary<string, string>> LoadOperationalAsync(CancellationToken token)
        {
            try
            {
                return CopyOperational((await ReadDocumentAsync(token).ConfigureAwait(false)).Operational);
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException)
            {
                return CopyOperational(null);
            }
        }

        /// <summary>
        /// Replace the operational prompt overrides under the lock, preserving the profiles. An empty map clears the
        /// section. Prefer <see cref="SetOperational"/>, which changes one key against the file as it is now.
        /// </summary>
        /// <param name="operational">The overrides (catalog key to override text).</param>
        /// <exception cref="ArgumentNullException"><paramref name="operational"/> is null.</exception>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        public void SaveOperational(Dictionary<string, string> operational)
        {
            if (operational == null) throw new ArgumentNullException(nameof(operational));
            Dictionary<string, string> copy = new Dictionary<string, string>(operational, StringComparer.Ordinal);
            Update((document, profiles) => document.Operational = copy.Count == 0 ? null : copy);
        }

        /// <summary>
        /// Replace the operational prompt overrides (see <see cref="SaveOperational"/>).
        /// </summary>
        /// <param name="operational">The overrides (catalog key to override text).</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>A task that completes when the file is written.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="operational"/> is null.</exception>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public Task SaveOperationalAsync(Dictionary<string, string> operational, CancellationToken token)
        {
            if (operational == null) throw new ArgumentNullException(nameof(operational));
            Dictionary<string, string> copy = new Dictionary<string, string>(operational, StringComparer.Ordinal);
            return UpdateAsync((document, profiles) => document.Operational = copy.Count == 0 ? null : copy, token);
        }

        /// <summary>
        /// Set or clear one operational prompt override under the lock, against the file as it is now, preserving the
        /// profiles and every other override.
        /// </summary>
        /// <param name="key">The catalog key.</param>
        /// <param name="content">The override text, or null to clear the override.</param>
        /// <returns>True when the stored overrides changed.</returns>
        /// <exception cref="ArgumentException"><paramref name="key"/> is blank.</exception>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        public bool SetOperational(string key, string? content)
        {
            if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("An operational prompt key is required.", nameof(key));
            bool changed = false;
            Update((document, profiles) =>
            {
                Dictionary<string, string> overrides = CopyOperational(document.Operational);
                if (content == null)
                {
                    changed = overrides.Remove(key);
                }
                else if (!overrides.TryGetValue(key, out string? existing) || !string.Equals(existing, content, StringComparison.Ordinal))
                {
                    overrides[key] = content;
                    changed = true;
                }

                document.Operational = overrides.Count == 0 ? null : overrides;
            });
            return changed;
        }

        /// <summary>
        /// The active prompt profile, or an all-empty default profile (which inherits every built-in prompt) when
        /// none is configured.
        /// </summary>
        /// <returns>The active profile.</returns>
        public PromptProfile GetActiveProfile()
        {
            List<PromptProfile> prompts = Load();
            foreach (PromptProfile profile in prompts)
            {
                if (profile.IsActive)
                {
                    return profile;
                }
            }

            return prompts.Count > 0 ? prompts[0] : new PromptProfile { Name = "Default", IsActive = true };
        }

        /// <summary>
        /// Resolves the system prompt, checking in order: the CLI override path, the active profile's system prompt,
        /// the settings path, <c>system-prompt.md</c> in the configuration directory, then the built-in default.
        /// </summary>
        /// <param name="cliOverridePath">An optional file path from a CLI flag; environment references are expanded.</param>
        /// <param name="settings">The current settings.</param>
        /// <returns>The system prompt.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="settings"/> is null.</exception>
        public string LoadSystemPrompt(string? cliOverridePath, MuxSettings settings)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (!string.IsNullOrWhiteSpace(cliOverridePath))
            {
                string expandedCliPath = EnvironmentReferenceExpander.Expand(cliOverridePath!);
                if (File.Exists(expandedCliPath))
                {
                    return File.ReadAllText(expandedCliPath);
                }
            }

            // The active prompt profile is the primary runtime mechanism: an explicit CLI path still wins, but a
            // customized profile system prompt takes precedence over the legacy settings/file paths. A blank profile
            // field inherits, so an unedited profile leaves the legacy chain untouched.
            string activeSystemPrompt = GetActiveProfile().SystemPrompt;
            if (!string.IsNullOrWhiteSpace(activeSystemPrompt))
            {
                return activeSystemPrompt;
            }

            if (!string.IsNullOrWhiteSpace(settings.SystemPromptPath))
            {
                string expandedSettingsPath = EnvironmentReferenceExpander.Expand(settings.SystemPromptPath!);
                if (File.Exists(expandedSettingsPath))
                {
                    return File.ReadAllText(expandedSettingsPath);
                }
            }

            string defaultPromptPath = PathOf(SystemPromptFileName);
            if (File.Exists(defaultPromptPath))
            {
                return File.ReadAllText(defaultPromptPath);
            }

            return Defaults.SystemPrompt;
        }

        #endregion

        #region Protected-Methods

        /// <inheritdoc/>
        protected override List<PromptProfile>? GetRecords(PromptsFile document)
        {
            return document.Prompts;
        }

        /// <inheritdoc/>
        protected override void SetRecords(PromptsFile document, List<PromptProfile> records)
        {
            document.Prompts = records;
        }

        /// <inheritdoc/>
        protected override void NormalizeRecords(List<PromptProfile> records)
        {
            NormalizeActiveProfile(records);
        }

        #endregion

        #region Private-Methods

        private static Dictionary<string, string> CopyOperational(Dictionary<string, string>? stored)
        {
            return stored == null
                ? new Dictionary<string, string>(StringComparer.Ordinal)
                : new Dictionary<string, string>(stored, StringComparer.Ordinal);
        }

        private static void NormalizeActiveProfile(List<PromptProfile> prompts)
        {
            bool seenActive = false;
            foreach (PromptProfile profile in prompts)
            {
                if (profile.IsActive && !seenActive)
                {
                    seenActive = true;
                }
                else
                {
                    profile.IsActive = false;
                }
            }

            if (!seenActive && prompts.Count > 0)
            {
                prompts[0].IsActive = true;
            }
        }

        #endregion
    }
}

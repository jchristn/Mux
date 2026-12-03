namespace Mux.Core.Settings
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Models;

    /// <summary>
    /// Reads and writes <c>prompts.json</c>: the switchable prompt profiles (exactly one active) and the operational
    /// prompt overrides (catalog key to override text). Also resolves the system prompt from its sources.
    /// <para>Thread safety: see <see cref="ConfigStore"/>. Saving profiles or overrides rewrites the whole file and keeps
    /// the other part as read, so two concurrent saves can race.</para>
    /// </summary>
    public sealed class PromptStore : ConfigStore
    {
        #region Public-Members

        /// <summary>The file name inside the configuration directory.</summary>
        public const string FileName = "prompts.json";

        /// <summary>The name of the optional system prompt file inside the configuration directory.</summary>
        public const string SystemPromptFileName = "system-prompt.md";

        /// <summary>The full path of the prompts file.</summary>
        public string FilePath => PathOf(FileName);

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
        /// Load the prompt profiles.
        /// </summary>
        /// <returns>The profiles; empty when the file is missing or not valid JSON.</returns>
        public List<PromptProfile> Load()
        {
            return ReadFile().Prompts ?? new List<PromptProfile>();
        }

        /// <summary>
        /// Load the prompt profiles.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The profiles; empty when the file is missing or not valid JSON.</returns>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task<List<PromptProfile>> LoadAsync(CancellationToken token)
        {
            PromptsFile file = await ReadFileAsync(token).ConfigureAwait(false);
            return file.Prompts ?? new List<PromptProfile>();
        }

        /// <summary>
        /// Save the prompt profiles. Exactly one profile is normalized to active (the first, if none or several are
        /// marked); the list passed in is updated in place. The operational overrides are preserved.
        /// </summary>
        /// <param name="prompts">The profiles to persist.</param>
        /// <exception cref="ArgumentNullException"><paramref name="prompts"/> is null.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        public void Save(List<PromptProfile> prompts)
        {
            if (prompts == null) throw new ArgumentNullException(nameof(prompts));
            EnsureSeeded();
            NormalizeActiveProfile(prompts);
            PromptsFile file = ReadFile();
            file.Prompts = prompts;
            ConfigJson.WriteFile(FilePath, file);
        }

        /// <summary>
        /// Save the prompt profiles (see <see cref="Save"/>).
        /// </summary>
        /// <param name="prompts">The profiles to persist.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>A task that completes when the file is written.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="prompts"/> is null.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task SaveAsync(List<PromptProfile> prompts, CancellationToken token)
        {
            if (prompts == null) throw new ArgumentNullException(nameof(prompts));
            EnsureSeeded();
            NormalizeActiveProfile(prompts);
            PromptsFile file = await ReadFileAsync(token).ConfigureAwait(false);
            file.Prompts = prompts;
            await ConfigJson.WriteFileAsync(FilePath, file, token).ConfigureAwait(false);
        }

        /// <summary>
        /// Load the operational prompt overrides.
        /// </summary>
        /// <returns>The overrides (ordinal keys); empty when none are stored.</returns>
        public Dictionary<string, string> LoadOperational()
        {
            return CopyOperational(ReadFile().Operational);
        }

        /// <summary>
        /// Load the operational prompt overrides.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The overrides (ordinal keys); empty when none are stored.</returns>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task<Dictionary<string, string>> LoadOperationalAsync(CancellationToken token)
        {
            PromptsFile file = await ReadFileAsync(token).ConfigureAwait(false);
            return CopyOperational(file.Operational);
        }

        /// <summary>
        /// Save the operational prompt overrides, preserving the profiles. An empty map clears the section.
        /// </summary>
        /// <param name="operational">The overrides (catalog key to override text).</param>
        /// <exception cref="ArgumentNullException"><paramref name="operational"/> is null.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        public void SaveOperational(Dictionary<string, string> operational)
        {
            if (operational == null) throw new ArgumentNullException(nameof(operational));
            PromptsFile file = ReadFile();
            file.Operational = operational.Count == 0 ? null : new Dictionary<string, string>(operational, StringComparer.Ordinal);
            WriteFile(file);
        }

        /// <summary>
        /// Save the operational prompt overrides (see <see cref="SaveOperational"/>).
        /// </summary>
        /// <param name="operational">The overrides (catalog key to override text).</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>A task that completes when the file is written.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="operational"/> is null.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task SaveOperationalAsync(Dictionary<string, string> operational, CancellationToken token)
        {
            if (operational == null) throw new ArgumentNullException(nameof(operational));
            PromptsFile file = await ReadFileAsync(token).ConfigureAwait(false);
            file.Operational = operational.Count == 0 ? null : new Dictionary<string, string>(operational, StringComparer.Ordinal);
            EnsureSeeded();
            await ConfigJson.WriteFileAsync(FilePath, file, token).ConfigureAwait(false);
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

        #region Private-Methods

        private PromptsFile ReadFile()
        {
            try
            {
                return ConfigJson.ReadFile<PromptsFile>(FilePath) ?? new PromptsFile();
            }
            catch (JsonException)
            {
                return new PromptsFile();
            }
        }

        private async Task<PromptsFile> ReadFileAsync(CancellationToken token)
        {
            try
            {
                return await ConfigJson.ReadFileAsync<PromptsFile>(FilePath, token).ConfigureAwait(false) ?? new PromptsFile();
            }
            catch (JsonException)
            {
                return new PromptsFile();
            }
        }

        private void WriteFile(PromptsFile file)
        {
            EnsureSeeded();
            ConfigJson.WriteFile(FilePath, file);
        }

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

namespace Mux.Core.Settings
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Subagents;

    /// <summary>
    /// Reads and writes the subagent definitions (<c>subagents.json</c>).
    /// <para>Thread safety: see <see cref="ConfigStore"/>.</para>
    /// </summary>
    public sealed class SubagentStore : ConfigStore
    {
        #region Public-Members

        /// <summary>The file name inside the configuration directory.</summary>
        public const string FileName = "subagents.json";

        /// <summary>The full path of the file.</summary>
        public string FilePath => PathOf(FileName);

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Bind the store to a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        public SubagentStore(string configDirectory) : base(configDirectory)
        {
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Load the subagent definitions.
        /// </summary>
        /// <returns>The definitions; empty when the file is missing, unreadable, or not valid JSON.</returns>
        public List<SubagentDefinition> Load()
        {
            try
            {
                return Convert(ConfigJson.ReadFile<SubagentsFile>(FilePath));
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException)
            {
                return new List<SubagentDefinition>();
            }
        }

        /// <summary>
        /// Load the subagent definitions.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The definitions; empty when the file is missing, unreadable, or not valid JSON.</returns>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task<List<SubagentDefinition>> LoadAsync(CancellationToken token)
        {
            try
            {
                return Convert(await ConfigJson.ReadFileAsync<SubagentsFile>(FilePath, token).ConfigureAwait(false));
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException)
            {
                return new List<SubagentDefinition>();
            }
        }

        /// <summary>
        /// Save the subagent definitions.
        /// </summary>
        /// <param name="subagents">The definitions to persist.</param>
        /// <exception cref="ArgumentNullException"><paramref name="subagents"/> is null.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        public void Save(List<SubagentDefinition> subagents)
        {
            if (subagents == null) throw new ArgumentNullException(nameof(subagents));
            EnsureSeeded();
            ConfigJson.WriteFile(FilePath, new SubagentsFile { Subagents = subagents });
        }

        /// <summary>
        /// Save the subagent definitions.
        /// </summary>
        /// <param name="subagents">The definitions to persist.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>A task that completes when the file is written.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="subagents"/> is null.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public Task SaveAsync(List<SubagentDefinition> subagents, CancellationToken token)
        {
            if (subagents == null) throw new ArgumentNullException(nameof(subagents));
            EnsureSeeded();
            return ConfigJson.WriteFileAsync(FilePath, new SubagentsFile { Subagents = subagents }, token);
        }

        #endregion

        #region Private-Methods

        private static List<SubagentDefinition> Convert(SubagentsFile? file)
        {
            return file?.Subagents ?? new List<SubagentDefinition>();
        }

        #endregion
    }
}

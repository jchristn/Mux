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
    /// Reads and writes the skills index (<c>skills.json</c>), which holds per-skill enablement and pinning.
    /// <para>Thread safety: see <see cref="ConfigStore"/>.</para>
    /// </summary>
    public sealed class SkillIndexStore : ConfigStore
    {
        #region Public-Members

        /// <summary>The file name inside the configuration directory.</summary>
        public const string FileName = "skills.json";

        /// <summary>The full path of the index file.</summary>
        public string FilePath => PathOf(FileName);

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Bind the store to a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        public SkillIndexStore(string configDirectory) : base(configDirectory)
        {
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Load the index entries.
        /// </summary>
        /// <returns>The entries; empty when the file is missing, unreadable, or not valid JSON.</returns>
        public List<SkillIndexEntry> Load()
        {
            try
            {
                return ConfigJson.ReadFile<SkillIndexFile>(FilePath)?.Skills ?? new List<SkillIndexEntry>();
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException)
            {
                return new List<SkillIndexEntry>();
            }
        }

        /// <summary>
        /// Load the index entries.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The entries; empty when the file is missing, unreadable, or not valid JSON.</returns>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public async Task<List<SkillIndexEntry>> LoadAsync(CancellationToken token)
        {
            try
            {
                SkillIndexFile? file = await ConfigJson.ReadFileAsync<SkillIndexFile>(FilePath, token).ConfigureAwait(false);
                return file?.Skills ?? new List<SkillIndexEntry>();
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException)
            {
                return new List<SkillIndexEntry>();
            }
        }

        /// <summary>
        /// Save the index entries.
        /// </summary>
        /// <param name="entries">The entries to persist.</param>
        /// <exception cref="ArgumentNullException"><paramref name="entries"/> is null.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        public void Save(List<SkillIndexEntry> entries)
        {
            if (entries == null) throw new ArgumentNullException(nameof(entries));
            EnsureSeeded();
            ConfigJson.WriteFile(FilePath, new SkillIndexFile { Skills = entries });
        }

        /// <summary>
        /// Save the index entries.
        /// </summary>
        /// <param name="entries">The entries to persist.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>A task that completes when the file is written.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="entries"/> is null.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public Task SaveAsync(List<SkillIndexEntry> entries, CancellationToken token)
        {
            if (entries == null) throw new ArgumentNullException(nameof(entries));
            EnsureSeeded();
            return ConfigJson.WriteFileAsync(FilePath, new SkillIndexFile { Skills = entries }, token);
        }

        #endregion
    }
}

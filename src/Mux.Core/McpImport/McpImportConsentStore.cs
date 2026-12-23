namespace Mux.Core.McpImport
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Settings;

    /// <summary>
    /// Remembers, per configuration file, whether the user imported from it or said no, in <c>mcp-import.json</c> in the
    /// mux configuration directory, so mux never asks about the same file twice. A file that does not parse is treated
    /// as empty and replaced on the next answer.
    /// <para>Thread safety: reads and writes within one process are serialized; writes are atomic on disk.</para>
    /// </summary>
    public sealed class McpImportConsentStore
    {
        #region Public-Members

        /// <summary>
        /// The file name inside the configuration directory.
        /// </summary>
        public const string FileName = "mcp-import.json";

        /// <summary>
        /// The full path of the file.
        /// </summary>
        public string FilePath { get; }

        #endregion

        #region Private-Members

        private static readonly SemaphoreSlim _Gate = new SemaphoreSlim(1, 1);

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="McpImportConsentStore"/> class.
        /// </summary>
        /// <param name="configDirectory">The mux configuration directory. Must not be null or blank.</param>
        /// <exception cref="ArgumentException">Thrown when <paramref name="configDirectory"/> is blank.</exception>
        public McpImportConsentStore(string configDirectory)
        {
            if (string.IsNullOrWhiteSpace(configDirectory)) throw new ArgumentException("The configuration directory is required.", nameof(configDirectory));
            FilePath = Path.Combine(configDirectory, FileName);
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Reads every remembered answer.
        /// </summary>
        /// <param name="token">Cancels the read.</param>
        /// <returns>The answers. Never null; empty when the file is missing or unreadable.</returns>
        public async Task<List<McpImportConsentEntry>> LoadAsync(CancellationToken token)
        {
            await _Gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                return (await ReadAsync(token).ConfigureAwait(false)).Decisions;
            }
            finally
            {
                _Gate.Release();
            }
        }

        /// <summary>
        /// Remembers an answer for each of the given files, replacing any earlier answer for the same file.
        /// </summary>
        /// <param name="locations">The files. Must not be null; an empty list writes nothing.</param>
        /// <param name="decision">The answer.</param>
        /// <param name="token">Cancels the write.</param>
        /// <returns>A task that completes when the file is written.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="locations"/> is null.</exception>
        public async Task RecordAsync(IReadOnlyList<McpImportLocation> locations, McpImportDecisionEnum decision, CancellationToken token)
        {
            if (locations == null) throw new ArgumentNullException(nameof(locations));
            if (locations.Count == 0) return;
            await _Gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                McpImportConsentFile file = await ReadAsync(token).ConfigureAwait(false);
                foreach (McpImportLocation location in locations)
                {
                    file.Decisions.RemoveAll(d => SameFile(d, location));
                    file.Decisions.Add(new McpImportConsentEntry
                    {
                        SourceId = location.SourceId,
                        Path = location.Path,
                        Decision = decision == McpImportDecisionEnum.Accepted ? "accepted" : "declined",
                        DecidedUtc = DateTime.UtcNow
                    });
                }

                Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                await ConfigJson.WriteFileAsync(FilePath, file, token).ConfigureAwait(false);
            }
            finally
            {
                _Gate.Release();
            }
        }

        /// <summary>
        /// Forgets the answers for the given source keys (or every answer when none are given), so mux asks again.
        /// </summary>
        /// <param name="sourceIds">The source ids to forget, or null or empty for all.</param>
        /// <param name="token">Cancels the write.</param>
        /// <returns>The number of answers removed.</returns>
        public async Task<int> ForgetAsync(IReadOnlyCollection<string>? sourceIds, CancellationToken token)
        {
            await _Gate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                McpImportConsentFile file = await ReadAsync(token).ConfigureAwait(false);
                int removed = sourceIds == null || sourceIds.Count == 0
                    ? file.Decisions.RemoveAll(d => true)
                    : file.Decisions.RemoveAll(d => sourceIds.Contains(d.SourceId, StringComparer.OrdinalIgnoreCase));
                if (removed > 0)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
                    await ConfigJson.WriteFileAsync(FilePath, file, token).ConfigureAwait(false);
                }

                return removed;
            }
            finally
            {
                _Gate.Release();
            }
        }

        /// <summary>
        /// Finds the remembered answer for one file.
        /// </summary>
        /// <param name="entries">The answers, from <see cref="LoadAsync"/>. Must not be null.</param>
        /// <param name="location">The file. Must not be null.</param>
        /// <returns>The answer, or null when the user was never asked.</returns>
        /// <exception cref="ArgumentNullException">Thrown when an argument is null.</exception>
        public static McpImportConsentEntry? Find(IEnumerable<McpImportConsentEntry> entries, McpImportLocation location)
        {
            if (entries == null) throw new ArgumentNullException(nameof(entries));
            if (location == null) throw new ArgumentNullException(nameof(location));
            return entries.LastOrDefault(d => SameFile(d, location));
        }

        #endregion

        #region Private-Methods

        private async Task<McpImportConsentFile> ReadAsync(CancellationToken token)
        {
            try
            {
                return await ConfigJson.ReadFileAsync<McpImportConsentFile>(FilePath, token).ConfigureAwait(false) ?? new McpImportConsentFile();
            }
            catch (JsonException)
            {
                return new McpImportConsentFile();
            }
        }

        private static bool SameFile(McpImportConsentEntry entry, McpImportLocation location)
        {
            return string.Equals(entry.SourceId, location.SourceId, StringComparison.OrdinalIgnoreCase)
                && string.Equals(entry.Path, location.Path, OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);
        }

        #endregion
    }
}

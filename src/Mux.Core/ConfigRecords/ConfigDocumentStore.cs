namespace Mux.Core.ConfigRecords
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Security.Cryptography;
    using System.Text;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Observability;
    using Mux.Core.Settings;

    /// <summary>
    /// Base of the stores that change one JSON configuration document under a cross-process lock. Every
    /// load-modify-save holds a <see cref="ConfigFileLock"/> named after the file (<c>mcp-servers.json</c> locks
    /// <c>mcp-servers.lock</c>), reads the file as it is now, applies one change, and writes it atomically. A change is
    /// refused while the file on disk does not parse, so a caller that turned a parse error into an empty list can
    /// never wipe the file.
    /// <para>Thread safety: safe to use concurrently from any number of threads and processes.</para>
    /// </summary>
    /// <typeparam name="TDocument">The type the whole file deserializes to.</typeparam>
    public abstract class ConfigDocumentStore<TDocument> : ConfigStore where TDocument : class, new()
    {
        #region Public-Members

        /// <summary>The full path of the file.</summary>
        public string FilePath => PathOf(DocumentFileName);

        /// <summary>The lock file name: the file name with <c>.lock</c> in place of its extension.</summary>
        public string LockFileName => Path.GetFileNameWithoutExtension(DocumentFileName) + ".lock";

        /// <summary>
        /// How long a write waits for another holder of the lock. Default 10 seconds; clamped to 100 milliseconds
        /// through 5 minutes.
        /// </summary>
        public TimeSpan LockTimeout
        {
            get => _LockTimeout;
            set => _LockTimeout = TimeSpan.FromMilliseconds(Math.Clamp(value.TotalMilliseconds, 100, 300000));
        }

        #endregion

        #region Protected-Members

        /// <summary>The file name inside the configuration directory, for example <c>mcp-servers.json</c>.</summary>
        protected abstract string DocumentFileName { get; }

        /// <summary>What a write saves, for the lock timeout message, for example <c>the MCP server change</c>.</summary>
        protected abstract string ChangeDescription { get; }

        #endregion

        #region Private-Members

        private TimeSpan _LockTimeout = TimeSpan.FromSeconds(10);

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Bind the store to a configuration directory.
        /// </summary>
        /// <param name="configDirectory">The configuration directory.</param>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        protected ConfigDocumentStore(string configDirectory) : base(configDirectory)
        {
        }

        #endregion

        #region Internal-Methods

        /// <summary>
        /// Apply a change to the document on disk under the lock and save it when it changed.
        /// </summary>
        /// <param name="change">Edits the normalized document in place. Runs under the lock; never call back into a
        /// store of the same file from it.</param>
        /// <returns>The document as saved, with hashes before and after.</returns>
        /// <exception cref="ConfigFileJsonException">The file on disk does not parse; it is left untouched.</exception>
        /// <exception cref="TimeoutException">The lock stayed busy for <see cref="LockTimeout"/>.</exception>
        /// <exception cref="IOException">The file could not be written.</exception>
        internal ConfigWriteResult<TDocument> Apply(Action<TDocument> change)
        {
            if (change == null) throw new ArgumentNullException(nameof(change));
            long started = Stopwatch.GetTimestamp();
            Activity? span = MuxConfigTelemetry.StartWrite(DocumentFileName);
            bool exists;
            ConfigWriteResult<TDocument> result;
            try
            {
                using (ConfigFileLock held = AcquireLock())
                {
                    EnsureSeeded();
                    exists = File.Exists(FilePath);
                    TDocument document = exists ? ParseDocument(AtomicFile.ReadAllTextShared(FilePath)) : CreateDocument();
                    result = ApplyLocked(document, exists, change);
                }
            }
            catch (Exception e)
            {
                MuxConfigTelemetry.RecordWrite(span, DocumentFileName, MuxConfigTelemetry.OutcomeOf(e), started);
                throw;
            }

            MuxConfigTelemetry.RecordWrite(span, DocumentFileName, WriteOutcome(exists, result), started);
            return result;
        }

        /// <summary>
        /// Apply a change to the document on disk under the lock (see <see cref="Apply"/>).
        /// </summary>
        /// <param name="change">Edits the normalized document in place. Runs under the lock.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The document as saved, with hashes before and after.</returns>
        internal async Task<ConfigWriteResult<TDocument>> ApplyAsync(Action<TDocument> change, CancellationToken token)
        {
            if (change == null) throw new ArgumentNullException(nameof(change));
            long started = Stopwatch.GetTimestamp();
            Activity? span = MuxConfigTelemetry.StartWrite(DocumentFileName);
            bool exists;
            ConfigWriteResult<TDocument> result;
            try
            {
                using (ConfigFileLock held = await AcquireLockAsync(token).ConfigureAwait(false))
                {
                    EnsureSeeded();
                    exists = File.Exists(FilePath);
                    TDocument document = exists ? ParseDocument(await AtomicFile.ReadAllTextSharedAsync(FilePath, token).ConfigureAwait(false)) : CreateDocument();
                    result = ApplyLocked(document, exists, change);
                }
            }
            catch (Exception e)
            {
                MuxConfigTelemetry.RecordWrite(span, DocumentFileName, MuxConfigTelemetry.OutcomeOf(e), started);
                throw;
            }

            MuxConfigTelemetry.RecordWrite(span, DocumentFileName, WriteOutcome(exists, result), started);
            return result;
        }

        /// <summary>
        /// The lowercase hex SHA-256 of a JSON text.
        /// </summary>
        /// <param name="json">The text.</param>
        /// <returns>The hash.</returns>
        internal static string Hash(string json)
        {
            byte[] digest = SHA256.HashData(Encoding.UTF8.GetBytes(json ?? string.Empty));
            return Convert.ToHexString(digest).ToLowerInvariant();
        }

        #endregion

        #region Protected-Methods

        /// <summary>
        /// The document to use when the file does not exist. Default: a new <typeparamref name="TDocument"/>.
        /// </summary>
        /// <returns>A new document.</returns>
        protected virtual TDocument CreateDocument()
        {
            return new TDocument();
        }

        /// <summary>
        /// Normalize a document read from disk, before a change is applied to it and again before it is written.
        /// Must be idempotent. Default: unchanged.
        /// </summary>
        /// <param name="document">The document; may be changed in place.</param>
        /// <returns>The normalized document (the same instance or a new one).</returns>
        protected virtual TDocument NormalizeDocument(TDocument document)
        {
            return document;
        }

        /// <summary>
        /// Read the document without the lock.
        /// </summary>
        /// <returns>The document; <see cref="CreateDocument"/> when the file is missing or blank.</returns>
        /// <exception cref="ConfigFileJsonException">The file is not valid JSON; the message names the file, line, and column.</exception>
        protected TDocument ReadDocument()
        {
            if (!File.Exists(FilePath)) return CreateDocument();
            return ParseDocument(AtomicFile.ReadAllTextShared(FilePath));
        }

        /// <summary>
        /// Read the document without the lock.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The document; <see cref="CreateDocument"/> when the file is missing or blank.</returns>
        /// <exception cref="ConfigFileJsonException">The file is not valid JSON.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        protected async Task<TDocument> ReadDocumentAsync(CancellationToken token)
        {
            if (!File.Exists(FilePath)) return CreateDocument();
            return ParseDocument(await AtomicFile.ReadAllTextSharedAsync(FilePath, token).ConfigureAwait(false));
        }

        /// <summary>
        /// Parse the file's text. A blank text is an empty document (a reader can momentarily see a just-created file
        /// as empty).
        /// </summary>
        /// <param name="json">The file's text.</param>
        /// <returns>The document.</returns>
        /// <exception cref="ConfigFileJsonException">The text is not valid JSON.</exception>
        protected TDocument ParseDocument(string json)
        {
            if (string.IsNullOrWhiteSpace(json)) return CreateDocument();
            try
            {
                return ConfigJson.Deserialize<TDocument>(json) ?? CreateDocument();
            }
            catch (JsonException ex)
            {
                throw ConfigFileJsonException.For(FilePath, ex);
            }
        }

        /// <summary>
        /// Take the file's lock.
        /// </summary>
        /// <returns>The held lock; dispose it to release.</returns>
        /// <exception cref="TimeoutException">The lock stayed busy for <see cref="LockTimeout"/>.</exception>
        protected ConfigFileLock AcquireLock()
        {
            return ConfigFileLock.Acquire(ConfigDirectory, LockFileName, LockTimeout, ChangeDescription);
        }

        /// <summary>
        /// Take the file's lock.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The held lock; dispose it to release.</returns>
        /// <exception cref="TimeoutException">The lock stayed busy for <see cref="LockTimeout"/>.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        protected Task<ConfigFileLock> AcquireLockAsync(CancellationToken token)
        {
            return ConfigFileLock.AcquireAsync(ConfigDirectory, LockFileName, LockTimeout, ChangeDescription, token);
        }

        #endregion

        #region Private-Methods

        private static string WriteOutcome(bool existed, ConfigWriteResult<TDocument> result)
        {
            bool written = !existed || !string.Equals(result.BeforeHash, result.AfterHash, StringComparison.Ordinal);
            return written ? MuxConfigTelemetry.OutcomeWritten : MuxConfigTelemetry.OutcomeUnchanged;
        }

        private ConfigWriteResult<TDocument> ApplyLocked(TDocument document, bool exists, Action<TDocument> change)
        {
            TDocument normalized = NormalizeDocument(document);
            string before = ConfigJson.Serialize(normalized);
            change(normalized);
            TDocument saved = NormalizeDocument(normalized);
            string after = ConfigJson.Serialize(saved);
            if (!exists || !string.Equals(before, after, StringComparison.Ordinal))
            {
                AtomicFile.WriteAllText(FilePath, after);
            }

            return new ConfigWriteResult<TDocument>(saved, Hash(before), Hash(after));
        }

        #endregion
    }
}

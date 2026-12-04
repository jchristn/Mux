namespace Mux.Core.ConfigRecords
{
    using System;
    using System.Diagnostics;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// The exclusive lock around every load-modify-save of one configuration file: a lock file (for example
    /// <c>mcp-servers.lock</c>) in the configuration directory opened with no sharing. The operating system holds the
    /// lock per open handle, so it excludes other processes and other handles in this process alike, and releases it
    /// if the process dies. The file is left in place on release (deleting it would let a waiter lock an unlinked file).
    /// <para>Thread safety: an instance is owned by one caller. The lock is not reentrant: taking it again while holding
    /// it waits until the timeout.</para>
    /// </summary>
    public sealed class ConfigFileLock : IDisposable
    {
        #region Public-Members

        /// <summary>The full path of the lock file.</summary>
        public string Path { get; }

        #endregion

        #region Private-Members

        private const int _PollMs = 5;
        private FileStream? _Stream;

        #endregion

        #region Constructors-and-Factories

        private ConfigFileLock(string path, FileStream stream)
        {
            Path = path;
            _Stream = stream;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Wait for and take the lock.
        /// </summary>
        /// <param name="configDirectory">The configuration directory; created when missing.</param>
        /// <param name="lockFileName">The lock file name inside it, for example <c>mcp-servers.lock</c>.</param>
        /// <param name="timeout">How long to wait for another holder to release it.</param>
        /// <param name="what">What the caller is saving, for the timeout message (for example <c>the MCP server change</c>).</param>
        /// <returns>The held lock; dispose it to release.</returns>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> or <paramref name="lockFileName"/> is blank.</exception>
        /// <exception cref="TimeoutException">The lock stayed held elsewhere for <paramref name="timeout"/>.</exception>
        public static ConfigFileLock Acquire(string configDirectory, string lockFileName, TimeSpan timeout, string what)
        {
            string path = PathFor(configDirectory, lockFileName);
            Stopwatch elapsed = Stopwatch.StartNew();
            while (true)
            {
                FileStream? stream = TryOpen(path);
                if (stream != null) return new ConfigFileLock(path, stream);
                if (elapsed.Elapsed >= timeout) throw Timeout(path, timeout, what);
                Thread.Sleep(_PollMs);
            }
        }

        /// <summary>
        /// Wait for and take the lock.
        /// </summary>
        /// <param name="configDirectory">The configuration directory; created when missing.</param>
        /// <param name="lockFileName">The lock file name inside it, for example <c>mcp-servers.lock</c>.</param>
        /// <param name="timeout">How long to wait for another holder to release it.</param>
        /// <param name="what">What the caller is saving, for the timeout message.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The held lock; dispose it to release.</returns>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> or <paramref name="lockFileName"/> is blank.</exception>
        /// <exception cref="TimeoutException">The lock stayed held elsewhere for <paramref name="timeout"/>.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled while waiting.</exception>
        public static async Task<ConfigFileLock> AcquireAsync(string configDirectory, string lockFileName, TimeSpan timeout, string what, CancellationToken token)
        {
            string path = PathFor(configDirectory, lockFileName);
            Stopwatch elapsed = Stopwatch.StartNew();
            while (true)
            {
                token.ThrowIfCancellationRequested();
                FileStream? stream = TryOpen(path);
                if (stream != null) return new ConfigFileLock(path, stream);
                if (elapsed.Elapsed >= timeout) throw Timeout(path, timeout, what);
                await Task.Delay(_PollMs, token).ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Release the lock. Idempotent.
        /// </summary>
        public void Dispose()
        {
            FileStream? stream = _Stream;
            _Stream = null;
            if (stream == null) return;
            try
            {
                stream.Dispose();
            }
            catch (IOException)
            {
            }
        }

        #endregion

        #region Private-Methods

        private static string PathFor(string configDirectory, string lockFileName)
        {
            if (string.IsNullOrWhiteSpace(configDirectory)) throw new ArgumentException("A configuration directory is required for a configuration lock.", nameof(configDirectory));
            if (string.IsNullOrWhiteSpace(lockFileName)) throw new ArgumentException("A lock file name is required.", nameof(lockFileName));
            Directory.CreateDirectory(configDirectory);
            return System.IO.Path.Combine(configDirectory, lockFileName);
        }

        private static FileStream? TryOpen(string path)
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.None);
            }
            catch (IOException)
            {
                return null;
            }
            catch (UnauthorizedAccessException)
            {
                return null;
            }
        }

        private static TimeoutException Timeout(string path, TimeSpan timeout, string what)
        {
            return new TimeoutException("Another mux process held " + path + " for " + (int)timeout.TotalMilliseconds + " ms; " + (string.IsNullOrWhiteSpace(what) ? "the change" : what) + " was not saved. Try again.");
        }

        #endregion
    }
}

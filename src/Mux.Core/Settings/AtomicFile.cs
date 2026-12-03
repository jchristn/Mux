namespace Mux.Core.Settings
{
    using System;
    using System.IO;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Shared reads and atomic writes for the files in the mux configuration directory. A write goes to a temporary
    /// sibling that is flushed to disk and then moved over the target, so a reader (or a process that dies mid-write)
    /// never sees a partly written file. A read shares the file with writers and deleters, so it never blocks an atomic
    /// replace. Both retry briefly on the transient sharing errors Windows raises while a replace is in flight.
    /// <para>Thread safety: safe to call concurrently. Concurrent writers to one path each replace it whole; the last
    /// one wins. Serialize load-modify-save sequences with a lock of your own.</para>
    /// </summary>
    public static class AtomicFile
    {
        #region Private-Members

        private const int _Attempts = 12;
        private const int _RetryDelayMs = 20;
        private const string _TempSuffix = ".tmp";
        private static readonly UTF8Encoding _Utf8 = new UTF8Encoding(false);
        private static readonly AsyncLocal<Action<string>?> _BeforeReplace = new AsyncLocal<Action<string>?>();

        #endregion

        #region Public-Methods

        /// <summary>
        /// Reads a text file while allowing concurrent readers, writers, and deleters.
        /// </summary>
        /// <param name="path">The file path.</param>
        /// <returns>The file contents.</returns>
        /// <exception cref="ArgumentException"><paramref name="path"/> is blank.</exception>
        /// <exception cref="FileNotFoundException">The file does not exist.</exception>
        /// <exception cref="IOException">The file stayed unreadable after every retry.</exception>
        public static string ReadAllTextShared(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("A file path is required.", nameof(path));
            string result = string.Empty;
            WithIoRetry(() =>
            {
                using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (StreamReader reader = new StreamReader(stream))
                {
                    result = reader.ReadToEnd();
                }
            });

            return result;
        }

        /// <summary>
        /// Reads a text file while allowing concurrent readers, writers, and deleters.
        /// </summary>
        /// <param name="path">The file path.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The file contents.</returns>
        /// <exception cref="ArgumentException"><paramref name="path"/> is blank.</exception>
        /// <exception cref="FileNotFoundException">The file does not exist.</exception>
        /// <exception cref="IOException">The file stayed unreadable after every retry.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled.</exception>
        public static async Task<string> ReadAllTextSharedAsync(string path, CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("A file path is required.", nameof(path));
            for (int attempt = 0; ; attempt++)
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    using (FileStream stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, 4096, FileOptions.Asynchronous))
                    using (StreamReader reader = new StreamReader(stream))
                    {
                        return await reader.ReadToEndAsync(token).ConfigureAwait(false);
                    }
                }
                catch (Exception ex) when (IsTransient(ex) && attempt < _Attempts - 1)
                {
                    await Task.Delay(_RetryDelayMs, token).ConfigureAwait(false);
                }
            }
        }

        /// <summary>
        /// Writes a text file atomically (UTF-8 without a byte order mark), creating its directory when needed.
        /// </summary>
        /// <param name="path">The destination path.</param>
        /// <param name="content">The content to write.</param>
        /// <exception cref="ArgumentException"><paramref name="path"/> is blank.</exception>
        /// <exception cref="ArgumentNullException"><paramref name="content"/> is null.</exception>
        /// <exception cref="IOException">The file could not be written or replaced.</exception>
        public static void WriteAllText(string path, string content)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("A file path is required.", nameof(path));
            if (content == null) throw new ArgumentNullException(nameof(content));
            string tempPath = PrepareTemp(path);
            try
            {
                using (FileStream stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    byte[] bytes = _Utf8.GetBytes(content);
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush(true);
                }

                _BeforeReplace.Value?.Invoke(tempPath);
                WithIoRetry(() => File.Move(tempPath, path, overwrite: true));
            }
            finally
            {
                TryDelete(tempPath);
            }
        }

        /// <summary>
        /// Writes a text file atomically (UTF-8 without a byte order mark), creating its directory when needed.
        /// </summary>
        /// <param name="path">The destination path.</param>
        /// <param name="content">The content to write.</param>
        /// <param name="token">Cancellation token. Cancellation before the replace leaves the target untouched.</param>
        /// <returns>A task that completes when the file is replaced.</returns>
        /// <exception cref="ArgumentException"><paramref name="path"/> is blank.</exception>
        /// <exception cref="ArgumentNullException"><paramref name="content"/> is null.</exception>
        /// <exception cref="IOException">The file could not be written or replaced.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled before the replace.</exception>
        public static async Task WriteAllTextAsync(string path, string content, CancellationToken token)
        {
            if (string.IsNullOrWhiteSpace(path)) throw new ArgumentException("A file path is required.", nameof(path));
            if (content == null) throw new ArgumentNullException(nameof(content));
            string tempPath = PrepareTemp(path);
            try
            {
                using (FileStream stream = new FileStream(tempPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, FileOptions.Asynchronous))
                {
                    byte[] bytes = _Utf8.GetBytes(content);
                    await stream.WriteAsync(bytes, 0, bytes.Length, token).ConfigureAwait(false);
                    await stream.FlushAsync(token).ConfigureAwait(false);
                    stream.Flush(true);
                }

                token.ThrowIfCancellationRequested();
                _BeforeReplace.Value?.Invoke(tempPath);
                for (int attempt = 0; ; attempt++)
                {
                    try
                    {
                        File.Move(tempPath, path, overwrite: true);
                        break;
                    }
                    catch (Exception ex) when (IsTransient(ex) && attempt < _Attempts - 1)
                    {
                        await Task.Delay(_RetryDelayMs, token).ConfigureAwait(false);
                    }
                }
            }
            finally
            {
                TryDelete(tempPath);
            }
        }

        #endregion

        #region Internal-Methods

        internal static IDisposable InterceptBeforeReplace(Action<string> callback)
        {
            Action<string>? previous = _BeforeReplace.Value;
            _BeforeReplace.Value = callback;
            return new AtomicFileInterceptScope(() => _BeforeReplace.Value = previous);
        }

        internal static void WithIoRetry(Action action)
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    action();
                    return;
                }
                catch (Exception ex) when (IsTransient(ex) && attempt < _Attempts - 1)
                {
                    Thread.Sleep(_RetryDelayMs);
                }
            }
        }

        #endregion

        #region Private-Methods

        private static bool IsTransient(Exception ex)
        {
            return ex is IOException || ex is UnauthorizedAccessException;
        }

        private static string PrepareTemp(string path)
        {
            string directory = Path.GetDirectoryName(Path.GetFullPath(path)) ?? ConfigDirectory.Resolve();
            Directory.CreateDirectory(directory);
            return Path.Combine(directory, Path.GetFileName(path) + "." + Path.GetRandomFileName() + _TempSuffix);
        }

        private static void TryDelete(string path)
        {
            try
            {
                if (File.Exists(path)) File.Delete(path);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        #endregion
    }
}

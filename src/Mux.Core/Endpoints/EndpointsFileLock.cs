namespace Mux.Core.Endpoints
{
    using System;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.ConfigRecords;

    /// <summary>
    /// The exclusive lock around every load-modify-save of <c>endpoints.json</c>: a <see cref="ConfigFileLock"/> on
    /// <c>endpoints.lock</c> in the configuration directory. The operating system holds the lock per open handle, so
    /// it excludes other processes and other handles in this process alike, and releases it if the process dies. The
    /// file is left in place on release (deleting it would let a waiter lock an unlinked file).
    /// <para>Thread safety: an instance is owned by one caller. The lock is not reentrant: taking it again while holding
    /// it waits until the timeout.</para>
    /// </summary>
    public sealed class EndpointsFileLock : IDisposable
    {
        #region Public-Members

        /// <summary>The lock file name inside the configuration directory.</summary>
        public const string FileName = "endpoints.lock";

        /// <summary>The full path of the lock file.</summary>
        public string Path => _Held.Path;

        #endregion

        #region Private-Members

        private const string _What = "the endpoint change";
        private readonly ConfigFileLock _Held;

        #endregion

        #region Constructors-and-Factories

        private EndpointsFileLock(ConfigFileLock held)
        {
            _Held = held;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Wait for and take the lock.
        /// </summary>
        /// <param name="configDirectory">The configuration directory; created when missing.</param>
        /// <param name="timeout">How long to wait for another holder to release it.</param>
        /// <returns>The held lock; dispose it to release.</returns>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        /// <exception cref="TimeoutException">The lock stayed held elsewhere for <paramref name="timeout"/>.</exception>
        public static EndpointsFileLock Acquire(string configDirectory, TimeSpan timeout)
        {
            return new EndpointsFileLock(ConfigFileLock.Acquire(configDirectory, FileName, timeout, _What));
        }

        /// <summary>
        /// Wait for and take the lock.
        /// </summary>
        /// <param name="configDirectory">The configuration directory; created when missing.</param>
        /// <param name="timeout">How long to wait for another holder to release it.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The held lock; dispose it to release.</returns>
        /// <exception cref="ArgumentException"><paramref name="configDirectory"/> is blank.</exception>
        /// <exception cref="TimeoutException">The lock stayed held elsewhere for <paramref name="timeout"/>.</exception>
        /// <exception cref="OperationCanceledException">The token was cancelled while waiting.</exception>
        public static async Task<EndpointsFileLock> AcquireAsync(string configDirectory, TimeSpan timeout, CancellationToken token)
        {
            return new EndpointsFileLock(await ConfigFileLock.AcquireAsync(configDirectory, FileName, timeout, _What, token).ConfigureAwait(false));
        }

        /// <summary>
        /// Release the lock. Idempotent.
        /// </summary>
        public void Dispose()
        {
            _Held.Dispose();
        }

        #endregion
    }
}

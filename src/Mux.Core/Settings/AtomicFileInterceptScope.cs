namespace Mux.Core.Settings
{
    using System;

    /// <summary>
    /// Removes a test interception installed with <see cref="AtomicFile.InterceptBeforeReplace"/> when disposed.
    /// </summary>
    internal sealed class AtomicFileInterceptScope : IDisposable
    {
        private readonly Action _Restore;
        private bool _Disposed;

        public AtomicFileInterceptScope(Action restore)
        {
            _Restore = restore;
        }

        public void Dispose()
        {
            if (_Disposed) return;
            _Disposed = true;
            _Restore();
        }
    }
}

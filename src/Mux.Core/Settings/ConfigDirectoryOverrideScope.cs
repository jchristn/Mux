namespace Mux.Core.Settings
{
    using System;

    /// <summary>
    /// Restores the previous configuration directory override when disposed (see <see cref="ConfigDirectory.PushOverride"/>).
    /// </summary>
    internal sealed class ConfigDirectoryOverrideScope : IDisposable
    {
        private readonly string? _PreviousConfigDirectory;
        private bool _Disposed;

        public ConfigDirectoryOverrideScope(string? previousConfigDirectory)
        {
            _PreviousConfigDirectory = previousConfigDirectory;
        }

        public void Dispose()
        {
            if (_Disposed)
            {
                return;
            }

            ConfigDirectory.RestoreOverride(_PreviousConfigDirectory);
            _Disposed = true;
        }
    }
}

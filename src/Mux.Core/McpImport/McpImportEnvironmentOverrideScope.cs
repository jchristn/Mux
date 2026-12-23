namespace Mux.Core.McpImport
{
    using System;

    internal sealed class McpImportEnvironmentOverrideScope : IDisposable
    {
        private readonly Func<string?, McpImportEnvironment>? _Previous;
        private bool _Disposed;

        internal McpImportEnvironmentOverrideScope(Func<string?, McpImportEnvironment>? previous)
        {
            _Previous = previous;
        }

        public void Dispose()
        {
            if (_Disposed) return;
            _Disposed = true;
            McpImportEnvironment.RestoreOverride(_Previous);
        }
    }
}

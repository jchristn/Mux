namespace Mux.Core.Endpoints
{
    using System;

    /// <summary>
    /// One entry of <see cref="EndpointWriteSuppression"/>: a file, the list hash written to it, when the entry
    /// expires, and its order among the entries. Immutable.
    /// </summary>
    internal sealed class SuppressedWrite
    {
        internal SuppressedWrite(string path, string hash, DateTime expiresUtc, long sequence)
        {
            Path = path;
            Hash = hash;
            ExpiresUtc = expiresUtc;
            Sequence = sequence;
        }

        internal string Path { get; }

        internal string Hash { get; }

        internal DateTime ExpiresUtc { get; }

        internal long Sequence { get; }
    }
}

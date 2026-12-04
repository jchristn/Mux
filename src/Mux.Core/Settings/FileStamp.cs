namespace Mux.Core.Settings
{
    using System;
    using System.IO;

    /// <summary>
    /// The metadata a configuration file watcher compares between polls: whether the file exists, its length, and its
    /// last write time. Immutable.
    /// </summary>
    internal sealed class FileStamp : IEquatable<FileStamp>
    {
        internal static readonly FileStamp Missing = new FileStamp(false, 0, 0);

        internal FileStamp(bool exists, long length, long writeTicks)
        {
            Exists = exists;
            Length = length;
            WriteTicks = writeTicks;
        }

        internal bool Exists { get; }

        internal long Length { get; }

        internal long WriteTicks { get; }

        internal static FileStamp Of(string path)
        {
            FileInfo file = new FileInfo(path);
            return file.Exists ? new FileStamp(true, file.Length, file.LastWriteTimeUtc.Ticks) : Missing;
        }

        public bool Equals(FileStamp? other)
        {
            return other != null && other.Exists == Exists && other.Length == Length && other.WriteTicks == WriteTicks;
        }

        public override bool Equals(object? obj)
        {
            return Equals(obj as FileStamp);
        }

        public override int GetHashCode()
        {
            return HashCode.Combine(Exists, Length, WriteTicks);
        }
    }
}

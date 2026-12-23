namespace Mux.Core.Setup
{
    using System;
    using System.Formats.Tar;
    using System.IO;
    using System.IO.Compression;

    /// <summary>
    /// Unpacks a release archive (<c>.tar.gz</c> or <c>.zip</c>) into a folder. Entries that would land outside the
    /// folder are refused by the framework extractors.
    /// <para>Thread safety: stateless; safe to call concurrently for different folders.</para>
    /// </summary>
    public static class ArchiveExtractor
    {
        #region Public-Methods

        /// <summary>
        /// Unpack an archive.
        /// </summary>
        /// <param name="archivePath">The archive; the format comes from its name. Required.</param>
        /// <param name="destination">The folder to unpack into; created when missing. Required.</param>
        /// <exception cref="UpdateVerificationException">The archive cannot be unpacked.</exception>
        public static void Extract(string archivePath, string destination)
        {
            ArgumentNullException.ThrowIfNull(archivePath);
            ArgumentNullException.ThrowIfNull(destination);
            Directory.CreateDirectory(destination);
            try
            {
                if (archivePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                {
                    ZipFile.ExtractToDirectory(archivePath, destination, true);
                    return;
                }

                using (FileStream file = File.OpenRead(archivePath))
                using (GZipStream gzip = new GZipStream(file, CompressionMode.Decompress))
                {
                    TarFile.ExtractToDirectory(gzip, destination, true);
                }
            }
            catch (Exception ex) when (ex is IOException || ex is InvalidDataException || ex is UnauthorizedAccessException || ex is FormatException)
            {
                throw new UpdateVerificationException("Could not unpack " + Path.GetFileName(archivePath) + ": " + ex.Message, ex);
            }
        }

        #endregion
    }
}

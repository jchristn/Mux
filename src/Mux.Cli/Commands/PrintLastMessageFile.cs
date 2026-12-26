namespace Mux.Cli.Commands
{
    using System;
    using System.IO;

    /// <summary>
    /// The <c>--output-last-message</c> file of a <c>mux print</c> run. Stateless.
    /// </summary>
    internal static class PrintLastMessageFile
    {
        /// <summary>
        /// Resolves the requested path and deletes a file left there by an earlier run.
        /// </summary>
        /// <param name="path">The path as given, which may hold environment variables, or null.</param>
        /// <returns>The full path, or null when none was requested.</returns>
        internal static string? PreparePath(string? path)
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                return null;
            }

            string fullPath = Path.GetFullPath(Environment.ExpandEnvironmentVariables(path.Trim()));
            if (File.Exists(fullPath))
            {
                File.Delete(fullPath);
            }

            return fullPath;
        }

        /// <summary>
        /// Writes the file through a temporary file in the same directory, which is created when missing.
        /// </summary>
        /// <param name="path">The full path from <see cref="PreparePath"/>. Must not be null.</param>
        /// <param name="content">The final assistant response.</param>
        internal static void Write(string path, string content)
        {
            string fullPath = Path.GetFullPath(path);
            string directory = Path.GetDirectoryName(fullPath) ?? Directory.GetCurrentDirectory();
            Directory.CreateDirectory(directory);

            string tempFile = Path.Combine(directory, Path.GetRandomFileName());
            try
            {
                File.WriteAllText(tempFile, content ?? string.Empty);
                if (File.Exists(fullPath))
                {
                    File.Delete(fullPath);
                }

                File.Move(tempFile, fullPath);
            }
            catch
            {
                if (File.Exists(tempFile))
                {
                    File.Delete(tempFile);
                }

                throw;
            }
        }
    }
}

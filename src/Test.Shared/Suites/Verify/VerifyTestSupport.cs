namespace Test.Shared.Suites.Verify
{
    using System;
    using System.IO;
    using System.Threading.Tasks;

    /// <summary>
    /// Shared helpers for the verify cases: portable shell commands and temporary directories.
    /// </summary>
    public static class VerifyTestSupport
    {
        #region Public-Members

        /// <summary>True on Windows, where commands run under cmd.exe.</summary>
        public static bool IsWindows => OperatingSystem.IsWindows();

        #endregion

        #region Public-Methods

        /// <summary>
        /// A command that succeeds only when <paramref name="file"/> (relative to the working directory) contains
        /// <paramref name="text"/>, and prints the file either way.
        /// </summary>
        /// <param name="file">The relative file name.</param>
        /// <param name="text">The text to look for.</param>
        /// <returns>The command line for the platform shell.</returns>
        public static string FileContainsCommand(string file, string text)
        {
            return IsWindows
                ? "type " + file + " & findstr /C:" + text + " " + file + " >NUL"
                : "cat " + file + "; grep -q " + text + " " + file;
        }

        /// <summary>A command that sleeps for about the given number of seconds.</summary>
        /// <param name="seconds">Seconds to sleep.</param>
        /// <returns>The command line.</returns>
        public static string SleepCommand(int seconds)
        {
            return IsWindows ? "ping -n " + (seconds + 1) + " 127.0.0.1 >NUL" : "sleep " + seconds;
        }

        /// <summary>A command that prints the working directory.</summary>
        /// <returns>The command line.</returns>
        public static string PrintWorkingDirectoryCommand()
        {
            return IsWindows ? "cd" : "pwd";
        }

        /// <summary>A command that writes a line to stderr.</summary>
        /// <param name="text">The text, without spaces or shell metacharacters.</param>
        /// <returns>The command line.</returns>
        public static string StdErrCommand(string text)
        {
            return IsWindows ? "echo " + text + " 1>&2" : "echo " + text + " >&2";
        }

        /// <summary>A command that prints <paramref name="count"/> numbered lines.</summary>
        /// <param name="count">How many lines.</param>
        /// <returns>The command line.</returns>
        public static string ManyLinesCommand(int count)
        {
            return IsWindows ? "for /L %i in (1,1," + count + ") do @echo line-%i" : "i=1; while [ $i -le " + count + " ]; do echo line-$i; i=$((i+1)); done";
        }

        /// <summary>
        /// Runs <paramref name="body"/> with a new temporary directory that is deleted afterwards.
        /// </summary>
        /// <param name="body">The work to run.</param>
        /// <returns>A task that completes when the work and cleanup finish.</returns>
        public static async Task WithTempAsync(Func<string, Task> body)
        {
            string dir = Path.Combine(Path.GetTempPath(), "mux-verify-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            dir = new DirectoryInfo(dir).FullName;
            try
            {
                await body(dir).ConfigureAwait(false);
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            }
        }

        #endregion
    }
}

namespace Mux.Core.Verify
{
    using System;
    using System.ComponentModel;
    using System.Diagnostics;
    using System.IO;
    using System.Runtime.InteropServices;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// Runs one command line through the platform shell (<c>/bin/sh -c</c>, or <c>cmd.exe /c</c> on Windows) with a
    /// timeout, capturing combined stdout and stderr and keeping only the last part of it.
    /// <para>Thread safety: stateless; safe to use from several threads at once.</para>
    /// </summary>
    public class ShellCommandRunner
    {
        #region Private-Members

        private const string TruncationMarker = "[earlier output trimmed]\n";

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="ShellCommandRunner"/> class.
        /// </summary>
        public ShellCommandRunner()
        {
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Runs a command and waits for it to finish, time out, or be cancelled.
        /// </summary>
        /// <param name="command">The command line. Required, not blank.</param>
        /// <param name="workingDirectory">The directory to run in. Required; must exist.</param>
        /// <param name="timeoutMs">The timeout in milliseconds; at least 1.</param>
        /// <param name="maxOutputChars">The most output characters to keep, counted from the end; at least 1.</param>
        /// <param name="cancellationToken">Cancels the run; the process tree is killed.</param>
        /// <returns>The result. A missing shell or directory gives a result with <see cref="ShellCommandResult.StartFailed"/> set.</returns>
        /// <exception cref="ArgumentException">The command or working directory is blank.</exception>
        /// <exception cref="ArgumentOutOfRangeException">A limit is below 1.</exception>
        /// <exception cref="OperationCanceledException">The caller cancelled; the process was killed.</exception>
        public virtual async Task<ShellCommandResult> RunAsync(string command, string workingDirectory, int timeoutMs, int maxOutputChars, CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(command)) throw new ArgumentException("A command is required.", nameof(command));
            if (string.IsNullOrWhiteSpace(workingDirectory)) throw new ArgumentException("A working directory is required.", nameof(workingDirectory));
            if (timeoutMs < 1) throw new ArgumentOutOfRangeException(nameof(timeoutMs), timeoutMs, "The timeout must be at least 1 ms.");
            if (maxOutputChars < 1) throw new ArgumentOutOfRangeException(nameof(maxOutputChars), maxOutputChars, "The output limit must be at least 1.");
            cancellationToken.ThrowIfCancellationRequested();

            Stopwatch stopwatch = Stopwatch.StartNew();
            if (!Directory.Exists(workingDirectory))
            {
                return new ShellCommandResult(-1, false, true, "The working directory does not exist: " + workingDirectory, false, stopwatch.ElapsedMilliseconds);
            }

            ProcessStartInfo startInfo = new ProcessStartInfo
            {
                WorkingDirectory = workingDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                RedirectStandardInput = true,
                UseShellExecute = false,
                CreateNoWindow = true
            };

            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                startInfo.FileName = "cmd.exe";
                startInfo.ArgumentList.Add("/c");
                startInfo.ArgumentList.Add(command);
            }
            else
            {
                startInfo.FileName = "/bin/sh";
                startInfo.ArgumentList.Add("-c");
                startInfo.ArgumentList.Add(command);
            }

            OutputTailBuffer buffer = new OutputTailBuffer(maxOutputChars, TruncationMarker);
            using (Process process = new Process { StartInfo = startInfo })
            {
                process.OutputDataReceived += (object sender, DataReceivedEventArgs e) => { if (e.Data != null) buffer.AppendLine(e.Data); };
                process.ErrorDataReceived += (object sender, DataReceivedEventArgs e) => { if (e.Data != null) buffer.AppendLine(e.Data); };

                try
                {
                    process.Start();
                }
                catch (Win32Exception ex)
                {
                    return new ShellCommandResult(-1, false, true, "The command could not start: " + ex.Message, false, stopwatch.ElapsedMilliseconds);
                }

                process.StandardInput.Close();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();

                bool timedOut = false;
                using (CancellationTokenSource timeout = new CancellationTokenSource(timeoutMs))
                using (CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token))
                {
                    try
                    {
                        await process.WaitForExitAsync(linked.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        timedOut = timeout.IsCancellationRequested && !cancellationToken.IsCancellationRequested;
                        KillTree(process);
                        if (!timedOut) throw;
                    }
                }

                if (!timedOut)
                {
                    // Drain the asynchronous readers so the last lines are not lost.
                    process.WaitForExit();
                }

                int exitCode = timedOut ? -1 : process.ExitCode;
                string output = buffer.ToString();
                if (timedOut)
                {
                    output += (output.Length > 0 && !output.EndsWith("\n", StringComparison.Ordinal) ? "\n" : string.Empty)
                        + "[killed after " + timeoutMs + " ms]";
                }

                return new ShellCommandResult(exitCode, timedOut, false, output, buffer.Truncated, stopwatch.ElapsedMilliseconds);
            }
        }

        #endregion

        #region Private-Methods

        private static void KillTree(Process process)
        {
            try
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException)
            {
                // The process already exited.
            }
            catch (Win32Exception)
            {
                // The process could not be killed; nothing more to do.
            }
        }

        #endregion
    }
}

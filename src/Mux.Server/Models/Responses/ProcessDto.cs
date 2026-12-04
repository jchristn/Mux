namespace Mux.Server.Models
{
    using System;
    using Mux.Core.Processes;

    /// <summary>
    /// A background process the model started with <c>process_start</c>, as listed by <c>GET /v3.0/api/processes</c>.
    /// </summary>
    public class ProcessDto
    {
        #region Public-Members

        /// <summary>Process id (mux's registry id, such as <c>p1</c>; not the OS pid).</summary>
        public string Id { get; set; } = String.Empty;

        /// <summary>Display name.</summary>
        public string Name { get; set; } = String.Empty;

        /// <summary>Command line.</summary>
        public string Command { get; set; } = String.Empty;

        /// <summary>Directory the process runs in.</summary>
        public string WorkingDirectory { get; set; } = String.Empty;

        /// <summary>Operating system process id.</summary>
        public int ProcessId { get; set; } = 0;

        /// <summary>Start time (UTC).</summary>
        public DateTime StartedUtc { get; set; } = DateTime.MinValue;

        /// <summary>Exit time (UTC), or null while running.</summary>
        public DateTime? ExitedUtc { get; set; } = null;

        /// <summary>Whether the process is running.</summary>
        public bool Running { get; set; } = false;

        /// <summary>Exit code once exited, else null.</summary>
        public int? ExitCode { get; set; } = null;

        /// <summary>Whether a user stopped the process.</summary>
        public bool StoppedByUser { get; set; } = false;

        /// <summary>Characters of output captured.</summary>
        public long OutputChars { get; set; } = 0;

        /// <summary>Characters of output the model has not read yet.</summary>
        public long UnreadChars { get; set; } = 0;

        #endregion

        #region Public-Methods

        /// <summary>
        /// Map a registry entry.
        /// </summary>
        /// <param name="info">The registry entry.</param>
        /// <returns>The DTO.</returns>
        /// <exception cref="ArgumentNullException">info is null.</exception>
        public static ProcessDto FromInfo(BackgroundProcessInfo info)
        {
            if (info == null) throw new ArgumentNullException(nameof(info));
            return new ProcessDto
            {
                Id = info.Id,
                Name = info.Name,
                Command = info.Command,
                WorkingDirectory = info.WorkingDirectory,
                ProcessId = info.ProcessId,
                StartedUtc = info.StartedUtc,
                ExitedUtc = info.ExitedUtc,
                Running = info.Running,
                ExitCode = info.ExitCode,
                StoppedByUser = info.StoppedByUser,
                OutputChars = info.OutputChars,
                UnreadChars = info.UnreadChars
            };
        }

        #endregion
    }
}

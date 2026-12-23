namespace Mux.Core.Models
{
    using System;
    using System.Text.Json.Serialization;

    /// <summary>
    /// Settings for the verify command: a shell command (for example <c>dotnet test</c>) that mux runs after a run
    /// in which a file-changing tool succeeded. When the command fails, its trimmed output is handed back to the
    /// model as a new user message so it can fix the problem, at most <see cref="MaxAttempts"/> times per run.
    /// Values are validated and clamped on assignment.
    /// <para>Thread safety: not thread-safe; treat an instance as immutable once shared.</para>
    /// </summary>
    public class VerifySettings
    {
        #region Private-Members

        private string? _Command = null;
        private int _MaxAttempts = 2;
        private int _TimeoutMs = 600_000;
        private int _OutputBytes = 16_384;

        #endregion

        #region Public-Members

        /// <summary>The smallest accepted <see cref="TimeoutMs"/>: 1000 (one second).</summary>
        public const int MinTimeoutMs = 1000;

        /// <summary>The largest accepted <see cref="TimeoutMs"/>: 3600000 (one hour).</summary>
        public const int MaxTimeoutMs = 3_600_000;

        /// <summary>The smallest accepted <see cref="OutputBytes"/>: 1024.</summary>
        public const int MinOutputBytes = 1024;

        /// <summary>The largest accepted <see cref="OutputBytes"/>: 1048576 (1 MiB).</summary>
        public const int MaxOutputBytes = 1_048_576;

        /// <summary>The largest accepted <see cref="MaxAttempts"/>: 10.</summary>
        public const int MaxAttemptsLimit = 10;

        /// <summary>
        /// The shell command to run, executed with <c>/bin/sh -c</c> (or <c>cmd.exe /c</c> on Windows) in the run's
        /// working directory. Null or blank (the default) turns verify off. Surrounding whitespace is trimmed.
        /// </summary>
        [JsonPropertyName("command")]
        public string? Command
        {
            get => _Command;
            set => _Command = string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        /// <summary>
        /// How many times a failing verify is handed back to the model in one run. 0 runs the command and reports
        /// the result without asking the model to fix it. Clamped to 0 to 10. Defaults to 2.
        /// </summary>
        [JsonPropertyName("maxAttempts")]
        public int MaxAttempts
        {
            get => _MaxAttempts;
            set => _MaxAttempts = Math.Clamp(value, 0, MaxAttemptsLimit);
        }

        /// <summary>
        /// How long the command may run before it is killed and counted as a failure, in milliseconds. Clamped to
        /// 1000 to 3600000. Defaults to 600000 (ten minutes).
        /// </summary>
        [JsonPropertyName("timeoutMs")]
        public int TimeoutMs
        {
            get => _TimeoutMs;
            set => _TimeoutMs = Math.Clamp(value, MinTimeoutMs, MaxTimeoutMs);
        }

        /// <summary>
        /// The most output, in characters, kept from the end of the command's combined stdout and stderr and handed
        /// to the model. Clamped to 1024 to 1048576. Defaults to 16384.
        /// </summary>
        [JsonPropertyName("outputBytes")]
        public int OutputBytes
        {
            get => _OutputBytes;
            set => _OutputBytes = Math.Clamp(value, MinOutputBytes, MaxOutputBytes);
        }

        /// <summary>True when a command is set, so verify runs.</summary>
        [JsonIgnore]
        public bool Enabled => _Command != null;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="VerifySettings"/> class with verify turned off.
        /// </summary>
        public VerifySettings()
        {
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Returns a copy of these settings.
        /// </summary>
        /// <returns>A new instance with the same values.</returns>
        public VerifySettings Clone()
        {
            return new VerifySettings
            {
                Command = _Command,
                MaxAttempts = _MaxAttempts,
                TimeoutMs = _TimeoutMs,
                OutputBytes = _OutputBytes
            };
        }

        #endregion
    }
}

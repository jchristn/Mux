namespace Mux.Server.Security
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// Limits failed authentication per source address with a fixed window. Once a source records
    /// <see cref="MaxFailures"/> failures inside <see cref="Window"/>, every further credential it presents (bearer key,
    /// typed key, bootstrap code, WebSocket ticket) is refused with <c>429 Too Many Requests</c> until the window ends,
    /// whether or not the credential is right, so a guess never learns anything while blocked.
    /// <para>Thread safety: every member is safe to call concurrently.</para>
    /// </summary>
    public sealed class FailedAuthLimiter
    {
        #region Private-Members

        private const int _MaxTrackedSources = 4096;

        private readonly object _Sync = new object();
        private readonly Dictionary<string, FailedAuthWindow> _Sources = new Dictionary<string, FailedAuthWindow>(StringComparer.OrdinalIgnoreCase);
        private readonly int _MaxFailures;
        private readonly TimeSpan _Window;
        private readonly Func<DateTime> _Clock;

        #endregion

        #region Public-Members

        /// <summary>
        /// Failures allowed per source inside one window before it is blocked.
        /// </summary>
        public int MaxFailures => _MaxFailures;

        /// <summary>
        /// Length of the fixed window.
        /// </summary>
        public TimeSpan Window => _Window;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="maxFailures">Failures allowed per window. Default 10, clamped to 1-10000.</param>
        /// <param name="window">Window length. Default 60 seconds, clamped to 1 second through 1 day.</param>
        /// <param name="clock">UTC clock; null uses <see cref="DateTime.UtcNow"/>.</param>
        public FailedAuthLimiter(int maxFailures = 10, TimeSpan? window = null, Func<DateTime>? clock = null)
        {
            _MaxFailures = Math.Clamp(maxFailures, 1, 10000);
            long ticks = Math.Clamp((window ?? TimeSpan.FromSeconds(60)).Ticks, TimeSpan.FromSeconds(1).Ticks, TimeSpan.FromDays(1).Ticks);
            _Window = TimeSpan.FromTicks(ticks);
            _Clock = clock ?? (() => DateTime.UtcNow);
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Seconds until the source may present a credential again, or 0 when it is not blocked.
        /// </summary>
        /// <param name="source">Source address. Null is treated as empty.</param>
        /// <returns>Whole seconds, rounded up; 0 when not blocked.</returns>
        public int RetryAfterSeconds(string? source)
        {
            lock (_Sync)
            {
                DateTime now = _Clock();
                if (!_Sources.TryGetValue(source ?? string.Empty, out FailedAuthWindow? window)) return 0;
                if (now - window.StartUtc >= _Window)
                {
                    _Sources.Remove(source ?? string.Empty);
                    return 0;
                }

                if (window.Failures < _MaxFailures) return 0;
                double remaining = (window.StartUtc + _Window - now).TotalSeconds;
                return Math.Max(1, (int)Math.Ceiling(remaining));
            }
        }

        /// <summary>
        /// Record one failed authentication from a source.
        /// </summary>
        /// <param name="source">Source address. Null is treated as empty.</param>
        public void RecordFailure(string? source)
        {
            string key = source ?? string.Empty;
            lock (_Sync)
            {
                DateTime now = _Clock();
                if (!_Sources.TryGetValue(key, out FailedAuthWindow? window) || now - window.StartUtc >= _Window)
                {
                    if (_Sources.Count >= _MaxTrackedSources) Sweep(now);
                    window = new FailedAuthWindow { StartUtc = now, Failures = 0 };
                    _Sources[key] = window;
                }

                window.Failures++;
            }
        }

        #endregion

        #region Private-Methods

        private void Sweep(DateTime now)
        {
            List<string> stale = new List<string>();
            foreach (KeyValuePair<string, FailedAuthWindow> entry in _Sources)
            {
                if (now - entry.Value.StartUtc >= _Window) stale.Add(entry.Key);
            }

            foreach (string key in stale) _Sources.Remove(key);
            if (_Sources.Count >= _MaxTrackedSources) _Sources.Clear();
        }

        #endregion
    }
}

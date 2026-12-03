namespace Mux.Server.Security
{
    using System;

    /// <summary>
    /// One source address's failed-authentication count inside the current fixed window. Owned and locked by
    /// <see cref="FailedAuthLimiter"/>.
    /// </summary>
    internal sealed class FailedAuthWindow
    {
        /// <summary>
        /// When the window started, UTC.
        /// </summary>
        internal DateTime StartUtc { get; set; }

        /// <summary>
        /// Failures recorded in the window.
        /// </summary>
        internal int Failures { get; set; }
    }
}

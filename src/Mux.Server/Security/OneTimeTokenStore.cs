namespace Mux.Server.Security
{
    using System;
    using System.Collections.Generic;
    using Mux.Core.Security;

    /// <summary>
    /// An in-memory store of short-lived opaque tokens: dashboard bootstrap codes and WebSocket tickets (consumed on
    /// first use) and dashboard sessions (validated until they expire or are revoked). Tokens come from
    /// <see cref="ApiKeyGenerator.GenerateToken"/> and never survive a server restart.
    /// <para>Thread safety: every member is safe to call concurrently.</para>
    /// </summary>
    public sealed class OneTimeTokenStore
    {
        #region Private-Members

        private readonly object _Sync = new object();
        private readonly Dictionary<string, DateTime> _Tokens = new Dictionary<string, DateTime>(StringComparer.Ordinal);
        private readonly TimeSpan _Lifetime;
        private readonly int _MaxEntries;
        private readonly Func<DateTime> _Clock;

        #endregion

        #region Public-Members

        /// <summary>
        /// How long an issued token stays valid.
        /// </summary>
        public TimeSpan Lifetime => _Lifetime;

        /// <summary>
        /// The number of tokens currently held, including expired ones not yet swept.
        /// </summary>
        public int Count
        {
            get
            {
                lock (_Sync) { return _Tokens.Count; }
            }
        }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="lifetime">Token lifetime. Clamped to 1 second through 7 days.</param>
        /// <param name="maxEntries">Most tokens held at once; issuing past it evicts the token closest to expiry.
        /// Clamped to 1-100000.</param>
        /// <param name="clock">UTC clock; null uses <see cref="DateTime.UtcNow"/>. Tests pass a fake clock.</param>
        public OneTimeTokenStore(TimeSpan lifetime, int maxEntries, Func<DateTime>? clock = null)
        {
            long ticks = Math.Clamp(lifetime.Ticks, TimeSpan.FromSeconds(1).Ticks, TimeSpan.FromDays(7).Ticks);
            _Lifetime = TimeSpan.FromTicks(ticks);
            _MaxEntries = Math.Clamp(maxEntries, 1, 100000);
            _Clock = clock ?? (() => DateTime.UtcNow);
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Issue a new token.
        /// </summary>
        /// <returns>The token and its expiry.</returns>
        public IssuedToken Issue()
        {
            string value = ApiKeyGenerator.GenerateToken();
            lock (_Sync)
            {
                DateTime now = _Clock();
                Sweep(now);
                while (_Tokens.Count >= _MaxEntries) EvictSoonest();
                DateTime expires = now + _Lifetime;
                _Tokens[value] = expires;
                return new IssuedToken(value, expires);
            }
        }

        /// <summary>
        /// Consume a single-use token: true when it was issued and has not expired, and it is removed either way.
        /// </summary>
        /// <param name="token">The presented token. Null or empty returns false.</param>
        /// <returns>True when the token was valid.</returns>
        public bool TryConsume(string? token)
        {
            if (String.IsNullOrEmpty(token)) return false;
            lock (_Sync)
            {
                if (!_Tokens.TryGetValue(token, out DateTime expires)) return false;
                _Tokens.Remove(token);
                return expires > _Clock();
            }
        }

        /// <summary>
        /// Whether a token is valid now, without consuming it. An expired token is removed.
        /// </summary>
        /// <param name="token">The presented token. Null or empty returns false.</param>
        /// <returns>True when the token was issued and has not expired or been revoked.</returns>
        public bool IsValid(string? token)
        {
            if (String.IsNullOrEmpty(token)) return false;
            lock (_Sync)
            {
                if (!_Tokens.TryGetValue(token, out DateTime expires)) return false;
                if (expires > _Clock()) return true;
                _Tokens.Remove(token);
                return false;
            }
        }

        /// <summary>
        /// Revoke a token.
        /// </summary>
        /// <param name="token">The token. Null or empty is ignored.</param>
        /// <returns>True when a token was removed.</returns>
        public bool Revoke(string? token)
        {
            if (String.IsNullOrEmpty(token)) return false;
            lock (_Sync) { return _Tokens.Remove(token); }
        }

        #endregion

        #region Private-Methods

        private void Sweep(DateTime now)
        {
            List<string> expired = new List<string>();
            foreach (KeyValuePair<string, DateTime> entry in _Tokens)
            {
                if (entry.Value <= now) expired.Add(entry.Key);
            }

            foreach (string key in expired) _Tokens.Remove(key);
        }

        private void EvictSoonest()
        {
            string? soonest = null;
            DateTime soonestExpiry = DateTime.MaxValue;
            foreach (KeyValuePair<string, DateTime> entry in _Tokens)
            {
                if (entry.Value < soonestExpiry)
                {
                    soonest = entry.Key;
                    soonestExpiry = entry.Value;
                }
            }

            if (soonest != null) _Tokens.Remove(soonest);
        }

        #endregion
    }
}

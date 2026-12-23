namespace Mux.Core.Setup
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// A parsed <c>SHA256SUMS</c> file in the format <c>sha256sum</c> writes: one <c>&lt;hex&gt;  &lt;name&gt;</c> line per
    /// file, with an optional <c>*</c> before the name for binary mode.
    /// <para>Thread safety: immutable after parsing; safe to share.</para>
    /// </summary>
    public sealed class ChecksumManifest
    {
        #region Public-Members

        /// <summary>How many entries the file lists.</summary>
        public int Count
        {
            get => _Entries.Count;
        }

        #endregion

        #region Private-Members

        private readonly Dictionary<string, string> _Entries;

        #endregion

        #region Constructors-and-Factories

        private ChecksumManifest(Dictionary<string, string> entries)
        {
            _Entries = entries;
        }

        /// <summary>
        /// Parse the file text. Lines that are not a 64-digit hex hash followed by a name are ignored.
        /// </summary>
        /// <param name="text">The file text. Required.</param>
        /// <returns>The manifest.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
        /// <exception cref="UpdateVerificationException">The same name is listed twice with different hashes.</exception>
        public static ChecksumManifest Parse(string text)
        {
            ArgumentNullException.ThrowIfNull(text);
            Dictionary<string, string> entries = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (string line in MinisignFormat.Lines(text))
            {
                int space = line.IndexOf(' ');
                if (space != 64) continue;
                string hash = line.Substring(0, 64).ToLowerInvariant();
                if (!IsHex(hash)) continue;
                string name = line.Substring(65).Trim();
                if (name.StartsWith('*')) name = name.Substring(1);
                if (name.Length == 0) continue;
                if (entries.TryGetValue(name, out string? existing) && !string.Equals(existing, hash, StringComparison.Ordinal))
                {
                    throw new UpdateVerificationException("SHA256SUMS lists " + name + " twice with different hashes.");
                }

                entries[name] = hash;
            }

            return new ChecksumManifest(entries);
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Look up a file's expected hash.
        /// </summary>
        /// <param name="name">The file name. Required.</param>
        /// <param name="sha256">The lower-case hex hash, or null.</param>
        /// <returns>True when the file is listed.</returns>
        public bool TryGet(string name, out string? sha256)
        {
            ArgumentNullException.ThrowIfNull(name);
            bool found = _Entries.TryGetValue(name, out string? value);
            sha256 = value;
            return found;
        }

        #endregion

        #region Private-Methods

        private static bool IsHex(string text)
        {
            foreach (char c in text)
            {
                if (!char.IsAsciiHexDigitLower(c) && !char.IsAsciiDigit(c)) return false;
            }

            return true;
        }

        #endregion
    }
}

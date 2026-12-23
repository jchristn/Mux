namespace Mux.Core.Setup
{
    using System;
    using System.Globalization;

    /// <summary>
    /// A release version such as <c>3.1.0</c> or <c>3.2.0-beta.1</c> (a leading <c>v</c> and any <c>+build</c> suffix
    /// are accepted and ignored), ordered by semantic-versioning rules: a pre-release sorts before its release.
    /// <para>Thread safety: immutable; safe to share.</para>
    /// </summary>
    public sealed class ReleaseVersion : IComparable<ReleaseVersion>
    {
        #region Public-Members

        /// <summary>The major number.</summary>
        public int Major { get; }

        /// <summary>The minor number.</summary>
        public int Minor { get; }

        /// <summary>The patch number.</summary>
        public int Patch { get; }

        /// <summary>The pre-release label without its dash, or empty for a release.</summary>
        public string PreRelease { get; }

        /// <summary>True when <see cref="PreRelease"/> is set.</summary>
        public bool IsPreRelease
        {
            get => PreRelease.Length > 0;
        }

        #endregion

        #region Constructors-and-Factories

        private ReleaseVersion(int major, int minor, int patch, string preRelease)
        {
            Major = major;
            Minor = minor;
            Patch = patch;
            PreRelease = preRelease;
        }

        /// <summary>
        /// Parse a version, or return false.
        /// </summary>
        /// <param name="text">The text, for example <c>3.1.0</c>, <c>v3.1.0</c>, or <c>3.1</c> (patch 0).</param>
        /// <param name="version">The version, or null when the text is not one.</param>
        /// <returns>True when the text is a version.</returns>
        public static bool TryParse(string? text, out ReleaseVersion? version)
        {
            version = null;
            if (string.IsNullOrWhiteSpace(text)) return false;
            string value = text.Trim();
            if (value.StartsWith('v') || value.StartsWith('V')) value = value.Substring(1);
            int plus = value.IndexOf('+');
            if (plus >= 0) value = value.Substring(0, plus);
            string pre = string.Empty;
            int dash = value.IndexOf('-');
            if (dash >= 0)
            {
                pre = value.Substring(dash + 1);
                value = value.Substring(0, dash);
                if (pre.Length == 0 || !IsIdentifierText(pre)) return false;
            }

            string[] parts = value.Split('.');
            if (parts.Length < 2 || parts.Length > 3) return false;
            int[] numbers = new int[3];
            for (int i = 0; i < parts.Length; i++)
            {
                if (parts[i].Length == 0 || !int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out numbers[i])) return false;
            }

            version = new ReleaseVersion(numbers[0], numbers[1], numbers[2], pre);
            return true;
        }

        /// <summary>
        /// Parse a version.
        /// </summary>
        /// <param name="text">The text. Required.</param>
        /// <returns>The version.</returns>
        /// <exception cref="FormatException">The text is not a version.</exception>
        public static ReleaseVersion Parse(string text)
        {
            if (!TryParse(text, out ReleaseVersion? version) || version == null) throw new FormatException("'" + text + "' is not a release version (expected something like 3.1.0).");
            return version;
        }

        #endregion

        #region Public-Methods

        /// <inheritdoc/>
        public int CompareTo(ReleaseVersion? other)
        {
            if (other == null) return 1;
            int result = Major.CompareTo(other.Major);
            if (result == 0) result = Minor.CompareTo(other.Minor);
            if (result == 0) result = Patch.CompareTo(other.Patch);
            if (result != 0) return result;
            if (!IsPreRelease && !other.IsPreRelease) return 0;
            if (!IsPreRelease) return 1;
            if (!other.IsPreRelease) return -1;
            return ComparePreRelease(PreRelease, other.PreRelease);
        }

        /// <summary>
        /// True when this version is newer than another.
        /// </summary>
        /// <param name="other">The other version; null counts as older.</param>
        /// <returns>True when newer.</returns>
        public bool IsNewerThan(ReleaseVersion? other)
        {
            return CompareTo(other) > 0;
        }

        /// <summary>
        /// The version as text, without a leading <c>v</c>.
        /// </summary>
        /// <returns>The text.</returns>
        public override string ToString()
        {
            string core = Major.ToString(CultureInfo.InvariantCulture) + "." + Minor.ToString(CultureInfo.InvariantCulture) + "." + Patch.ToString(CultureInfo.InvariantCulture);
            return IsPreRelease ? core + "-" + PreRelease : core;
        }

        #endregion

        #region Private-Methods

        private static bool IsIdentifierText(string text)
        {
            foreach (char c in text)
            {
                if (!(char.IsAsciiLetterOrDigit(c) || c == '.' || c == '-')) return false;
            }

            return true;
        }

        private static int ComparePreRelease(string left, string right)
        {
            string[] a = left.Split('.');
            string[] b = right.Split('.');
            for (int i = 0; i < Math.Min(a.Length, b.Length); i++)
            {
                bool aNumeric = int.TryParse(a[i], NumberStyles.None, CultureInfo.InvariantCulture, out int aNumber);
                bool bNumeric = int.TryParse(b[i], NumberStyles.None, CultureInfo.InvariantCulture, out int bNumber);
                int result;
                if (aNumeric && bNumeric) result = aNumber.CompareTo(bNumber);
                else if (aNumeric) result = -1;
                else if (bNumeric) result = 1;
                else result = string.CompareOrdinal(a[i], b[i]);
                if (result != 0) return result;
            }

            return a.Length.CompareTo(b.Length);
        }

        #endregion
    }
}

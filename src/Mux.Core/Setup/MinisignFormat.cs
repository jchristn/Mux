namespace Mux.Core.Setup
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    /// <summary>
    /// Text helpers shared by the minisign key and signature parsers.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class MinisignFormat
    {
        #region Public-Methods

        /// <summary>
        /// The key id as minisign prints it: the 8 bytes read as a little-endian integer, in 16 upper-case hex digits.
        /// </summary>
        /// <param name="keyId">The 8-byte key id. Required.</param>
        /// <returns>The hex text.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="keyId"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="keyId"/> is not 8 bytes.</exception>
        public static string KeyIdHex(byte[] keyId)
        {
            ArgumentNullException.ThrowIfNull(keyId);
            if (keyId.Length != 8) throw new ArgumentException("A key id is 8 bytes.", nameof(keyId));
            ulong value = BitConverter.ToUInt64(keyId, 0);
            if (!BitConverter.IsLittleEndian) value = System.Buffers.Binary.BinaryPrimitives.ReverseEndianness(value);
            return value.ToString("X16", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// The non-blank lines of a text, without their line endings (Windows and Unix endings are both accepted).
        /// </summary>
        /// <param name="text">The text. Required.</param>
        /// <returns>The lines. Never null.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
        public static List<string> Lines(string text)
        {
            ArgumentNullException.ThrowIfNull(text);
            List<string> lines = new List<string>();
            foreach (string raw in text.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n'))
            {
                // Only the line ending is removed: a trusted comment is signed byte for byte, spaces included.
                string line = raw.TrimEnd('\r');
                if (line.Trim().Length > 0) lines.Add(line);
            }

            return lines;
        }

        /// <summary>
        /// The last line of a text that does not start with the given comment prefix.
        /// </summary>
        /// <param name="text">The text. Required.</param>
        /// <param name="commentPrefix">The prefix that marks a comment line. Required.</param>
        /// <returns>The line.</returns>
        /// <exception cref="UpdateVerificationException">The text has no such line.</exception>
        public static string LastPayloadLine(string text, string commentPrefix)
        {
            string? found = null;
            foreach (string line in Lines(text))
            {
                if (!line.StartsWith(commentPrefix, StringComparison.Ordinal)) found = line;
            }

            if (found == null) throw new UpdateVerificationException("The minisign text has no key or signature line.");
            return found;
        }

        /// <summary>
        /// Decode base64, turning a format error into an <see cref="UpdateVerificationException"/>.
        /// </summary>
        /// <param name="line">The base64 text. Required.</param>
        /// <param name="what">What the text holds, for the message.</param>
        /// <returns>The bytes.</returns>
        /// <exception cref="UpdateVerificationException">The text is not base64.</exception>
        public static byte[] DecodeBase64(string line, string what)
        {
            try
            {
                return Convert.FromBase64String(line);
            }
            catch (FormatException ex)
            {
                throw new UpdateVerificationException("The " + what + " is not valid base64.", ex);
            }
        }

        #endregion
    }
}

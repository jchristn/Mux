namespace Mux.Localization
{
    using System;
    using System.Text;

    /// <summary>
    /// Builds the pseudo-locales from English text, the same way Mux Cloud does: <c>qps-ploc</c> accents every ASCII
    /// letter, brackets the text, and pads it about 35 percent so truncation shows; <c>qps-rtl</c> wraps the text in a
    /// right-to-left override. Placeholders (<c>{0}</c>) and brace escapes are left untouched. Thread-safe.
    /// </summary>
    public static class PseudoLocalizer
    {
        #region Public-Members

        /// <summary>
        /// The character that opens every <c>qps-ploc</c> value.
        /// </summary>
        public const char ExpansionOpen = '[';

        /// <summary>
        /// The right-to-left override (U+202E) that opens every <c>qps-rtl</c> value.
        /// </summary>
        public const char RightToLeftOverride = '‮';

        /// <summary>
        /// The pop directional formatting mark (U+202C) that closes every <c>qps-rtl</c> value.
        /// </summary>
        public const char PopDirectionalFormatting = '‬';

        #endregion

        #region Private-Members

        private const string _Plain = "abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ";
        private const string _Accented = "ȧƀƈḓḗƒɠħīĵķŀḿƞǿƥɋřşŧŭṽẇẋẏẑȦƁƇḒḖƑƓĦĪĴĶĿḾȠǾƤɊŘŞŦŬṼẆẊẎẐ";

        #endregion

        #region Public-Methods

        /// <summary>
        /// The <c>qps-ploc</c> form of an English value.
        /// </summary>
        /// <param name="value">The English value. Null is treated as empty.</param>
        /// <returns>The accented, bracketed, padded value.</returns>
        public static string Expand(string? value)
        {
            string text = value ?? String.Empty;
            StringBuilder builder = new StringBuilder(text.Length * 2 + 4);
            builder.Append(ExpansionOpen);
            int i = 0;
            while (i < text.Length)
            {
                int skip = PlaceholderLength(text, i);
                if (skip > 0)
                {
                    builder.Append(text, i, skip);
                    i += skip;
                    continue;
                }

                char c = text[i];
                int index = _Plain.IndexOf(c);
                builder.Append(index >= 0 ? _Accented[index] : c);
                i++;
            }

            builder.Append(' ');
            builder.Append('~', Math.Max(1, (int)Math.Round(text.Length * 0.35)));
            builder.Append(']');
            return builder.ToString();
        }

        /// <summary>
        /// The <c>qps-rtl</c> form of an English value.
        /// </summary>
        /// <param name="value">The English value. Null is treated as empty.</param>
        /// <returns>The value wrapped in a right-to-left override.</returns>
        public static string RightToLeft(string? value)
        {
            return RightToLeftOverride + (value ?? String.Empty) + PopDirectionalFormatting;
        }

        #endregion

        #region Private-Methods

        // Length of a placeholder or brace escape starting at index, or 0.
        private static int PlaceholderLength(string text, int index)
        {
            char c = text[index];
            if (c != '{' && c != '}') return 0;
            if (index + 1 < text.Length && text[index + 1] == c) return 2;
            if (c == '}') return 1;
            int close = text.IndexOf('}', index + 1);
            return close < 0 ? 1 : close - index + 1;
        }

        #endregion
    }
}

namespace Mux.Localization
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;

    /// <summary>
    /// Locale-aware display formatters shared by every C# surface. Numbers and dates take an explicit culture; text
    /// with words or units (relative time, durations, bytes, lists) takes a <see cref="Translator"/> so the wording
    /// and plural forms come from the catalog (<c>common.*</c> keys). Display only: never use these for files, logs,
    /// or machine output. Thread-safe.
    /// </summary>
    public static class LocaleFormatters
    {
        #region Private-Members

        private static readonly string[] _ByteUnits = { "B", "KB", "MB", "GB", "TB", "PB" };

        #endregion

        #region Public-Methods

        /// <summary>
        /// Format an integer with the culture's group separators.
        /// </summary>
        /// <param name="value">The value.</param>
        /// <param name="culture">The culture. Required.</param>
        /// <returns>The formatted integer.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="culture"/> is null.</exception>
        public static string FormatInteger(long value, CultureInfo culture)
        {
            ArgumentNullException.ThrowIfNull(culture);
            return value.ToString("#,##0", culture);
        }

        /// <summary>
        /// Format a number with the culture's separators, keeping up to three decimals.
        /// </summary>
        /// <param name="value">The value.</param>
        /// <param name="culture">The culture. Required.</param>
        /// <returns>The formatted number.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="culture"/> is null.</exception>
        public static string FormatNumber(double value, CultureInfo culture)
        {
            ArgumentNullException.ThrowIfNull(culture);
            return value.ToString("#,##0.###", culture);
        }

        /// <summary>
        /// Format a fraction (0.25 is 25 percent) as a percentage with one decimal.
        /// </summary>
        /// <param name="fraction">The fraction.</param>
        /// <param name="culture">The culture. Required.</param>
        /// <returns>The formatted percentage.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="culture"/> is null.</exception>
        public static string FormatPercent(double fraction, CultureInfo culture)
        {
            ArgumentNullException.ThrowIfNull(culture);
            return fraction.ToString("P1", culture);
        }

        /// <summary>
        /// Format a date with the culture's short-date pattern.
        /// </summary>
        /// <param name="value">The date.</param>
        /// <param name="culture">The culture. Required.</param>
        /// <returns>The formatted date.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="culture"/> is null.</exception>
        public static string FormatDate(DateTime value, CultureInfo culture)
        {
            ArgumentNullException.ThrowIfNull(culture);
            return value.ToString("d", culture);
        }

        /// <summary>
        /// Format a time with the culture's short-time pattern.
        /// </summary>
        /// <param name="value">The time.</param>
        /// <param name="culture">The culture. Required.</param>
        /// <returns>The formatted time.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="culture"/> is null.</exception>
        public static string FormatTime(DateTime value, CultureInfo culture)
        {
            ArgumentNullException.ThrowIfNull(culture);
            return value.ToString("t", culture);
        }

        /// <summary>
        /// Format a date and time with the culture's short date and short time patterns.
        /// </summary>
        /// <param name="value">The value.</param>
        /// <param name="culture">The culture. Required.</param>
        /// <returns>The formatted date and time.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="culture"/> is null.</exception>
        public static string FormatDateTime(DateTime value, CultureInfo culture)
        {
            ArgumentNullException.ThrowIfNull(culture);
            return value.ToString("g", culture);
        }

        /// <summary>
        /// Format a byte count with 1024-based units (<c>1.5 KB</c>) in the culture of a culture name.
        /// </summary>
        /// <param name="bytes">The byte count; negative values keep their sign.</param>
        /// <param name="culture">The culture. Required.</param>
        /// <returns>The formatted size.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="culture"/> is null.</exception>
        public static string FormatBytes(long bytes, CultureInfo culture)
        {
            ArgumentNullException.ThrowIfNull(culture);
            return FormatBytes(bytes, For(culture), culture);
        }

        /// <summary>
        /// Format a byte count with 1024-based units in a translator's locale.
        /// </summary>
        /// <param name="bytes">The byte count; negative values keep their sign.</param>
        /// <param name="translator">The translator. Required.</param>
        /// <returns>The formatted size.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="translator"/> is null.</exception>
        public static string FormatBytes(long bytes, Translator translator)
        {
            ArgumentNullException.ThrowIfNull(translator);
            return FormatBytes(bytes, translator, translator.Culture);
        }

        /// <summary>
        /// Format a duration compactly (<c>450 ms</c>, <c>3.5s</c>, <c>2m 5s</c>, <c>1h 2m</c>, <c>3d 4h</c>).
        /// </summary>
        /// <param name="duration">The duration; a negative value uses its magnitude.</param>
        /// <param name="culture">The culture. Required.</param>
        /// <returns>The formatted duration.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="culture"/> is null.</exception>
        public static string FormatDuration(TimeSpan duration, CultureInfo culture)
        {
            ArgumentNullException.ThrowIfNull(culture);
            return FormatDuration(duration, For(culture), culture);
        }

        /// <summary>
        /// Format a duration compactly in a translator's locale.
        /// </summary>
        /// <param name="duration">The duration; a negative value uses its magnitude.</param>
        /// <param name="translator">The translator. Required.</param>
        /// <returns>The formatted duration.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="translator"/> is null.</exception>
        public static string FormatDuration(TimeSpan duration, Translator translator)
        {
            ArgumentNullException.ThrowIfNull(translator);
            return FormatDuration(duration, translator, translator.Culture);
        }

        /// <summary>
        /// Format a coarse relative time (<c>just now</c>, <c>5 minutes ago</c>, <c>in 2 hours</c>).
        /// </summary>
        /// <param name="value">The instant described.</param>
        /// <param name="nowUtc">The reference now.</param>
        /// <param name="culture">The culture. Required.</param>
        /// <returns>The phrase.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="culture"/> is null.</exception>
        public static string FormatRelativeTime(DateTime value, DateTime nowUtc, CultureInfo culture)
        {
            ArgumentNullException.ThrowIfNull(culture);
            return FormatRelativeTime(value, nowUtc, For(culture));
        }

        /// <summary>
        /// Format a coarse relative time in a translator's locale, with the locale's plural forms.
        /// </summary>
        /// <param name="value">The instant described.</param>
        /// <param name="nowUtc">The reference now.</param>
        /// <param name="translator">The translator. Required.</param>
        /// <returns>The phrase.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="translator"/> is null.</exception>
        public static string FormatRelativeTime(DateTime value, DateTime nowUtc, Translator translator)
        {
            ArgumentNullException.ThrowIfNull(translator);
            TimeSpan delta = nowUtc - value;
            bool past = delta >= TimeSpan.Zero;
            TimeSpan magnitude = past ? delta : delta.Negate();
            if (magnitude.TotalSeconds < 45.0) return translator.T("common.relative.justNow");

            long amount;
            string unit;
            if (magnitude.TotalMinutes < 60.0)
            {
                amount = Math.Max(1, (long)Math.Round(magnitude.TotalMinutes));
                unit = "minutes";
            }
            else if (magnitude.TotalHours < 24.0)
            {
                amount = Math.Max(1, (long)Math.Round(magnitude.TotalHours));
                unit = "hours";
            }
            else if (magnitude.TotalDays < 30.0)
            {
                amount = Math.Max(1, (long)Math.Round(magnitude.TotalDays));
                unit = "days";
            }
            else if (magnitude.TotalDays < 365.0)
            {
                amount = Math.Max(1, (long)Math.Round(magnitude.TotalDays / 30.0));
                unit = "months";
            }
            else
            {
                amount = Math.Max(1, (long)Math.Round(magnitude.TotalDays / 365.0));
                unit = "years";
            }

            return translator.Plural("common.relative." + unit + (past ? "Ago" : "Ahead"), amount);
        }

        /// <summary>
        /// Join items as a list in the culture's language (<c>a, b, and c</c>; <c>a, b und c</c>).
        /// </summary>
        /// <param name="items">The items. Null or empty returns an empty string.</param>
        /// <param name="culture">The culture. Required.</param>
        /// <returns>The joined list.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="culture"/> is null.</exception>
        public static string FormatList(IReadOnlyList<string>? items, CultureInfo culture)
        {
            ArgumentNullException.ThrowIfNull(culture);
            return FormatList(items, For(culture));
        }

        /// <summary>
        /// Join items as a list with the translator's CLDR list patterns (<c>common.list.*</c>).
        /// </summary>
        /// <param name="items">The items. Null or empty returns an empty string.</param>
        /// <param name="translator">The translator. Required.</param>
        /// <returns>The joined list.</returns>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="translator"/> is null.</exception>
        public static string FormatList(IReadOnlyList<string>? items, Translator translator)
        {
            ArgumentNullException.ThrowIfNull(translator);
            if (items == null || items.Count == 0) return String.Empty;
            if (items.Count == 1) return items[0];
            if (items.Count == 2) return translator.T("common.list.pair", items[0], items[1]);
            string result = translator.T("common.list.end", items[items.Count - 2], items[items.Count - 1]);
            for (int i = items.Count - 3; i >= 0; i--)
            {
                result = translator.T(i == 0 ? "common.list.start" : "common.list.middle", items[i], result);
            }

            return result;
        }

        #endregion

        #region Private-Methods

        private static Translator For(CultureInfo culture)
        {
            return new Translator(LocaleRegistry.Match(culture.Name) ?? LocaleRegistry.SourceLocaleCode);
        }

        private static string FormatBytes(long bytes, Translator translator, CultureInfo culture)
        {
            bool negative = bytes < 0;
            double magnitude = negative ? -(double)bytes : bytes;
            int unit = 0;
            while (magnitude >= 1024.0 && unit < _ByteUnits.Length - 1)
            {
                magnitude /= 1024.0;
                unit++;
            }

            string number = (negative ? "-" : String.Empty) + magnitude.ToString(unit == 0 ? "#,##0" : "#,##0.#", culture);
            return translator.T("common.bytes." + _ByteUnits[unit], number);
        }

        private static string FormatDuration(TimeSpan duration, Translator translator, CultureInfo culture)
        {
            TimeSpan span = duration < TimeSpan.Zero ? duration.Negate() : duration;
            if (span.TotalMilliseconds < 1000.0)
            {
                return translator.T("common.duration.milliseconds", Math.Round(span.TotalMilliseconds).ToString("#,##0", culture));
            }

            if (span.TotalSeconds < 60.0) return translator.T("common.duration.seconds", span.TotalSeconds.ToString("#,##0.#", culture));
            if (span.TotalMinutes < 60.0) return translator.T("common.duration.minutesSeconds", span.Minutes.ToString(culture), span.Seconds.ToString(culture));
            if (span.TotalHours < 24.0) return translator.T("common.duration.hoursMinutes", span.Hours.ToString(culture), span.Minutes.ToString(culture));
            return translator.T("common.duration.daysHours", ((long)span.TotalDays).ToString(culture), span.Hours.ToString(culture));
        }

        #endregion
    }
}

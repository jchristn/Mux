namespace Mux.Server.Routes
{
    using System;
    using System.Collections.Generic;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Core.Enums;
    using Mux.Core.Sessions;
    using Mux.Core.Telemetry;
    using Mux.Server.Exceptions;
    using Mux.Server.Http;
    using WatsonWebserver.Core;

    /// <summary>
    /// Reads the usage routes' shared query parameters into a <see cref="UsageFilter"/>: the window (<c>fromUtc</c>
    /// inclusive and <c>toUtc</c> exclusive, ISO 8601 UTC times, or a <c>range</c> keyword), <c>endpoint</c>, <c>model</c>, <c>session</c>,
    /// <c>label</c> (comma-separated), <c>tag</c> (comma-separated <c>key:value</c>), <c>callKind</c>, and
    /// <c>success</c>.
    /// <para>Thread safety: stateless.</para>
    /// </summary>
    public static class UsageFilterParser
    {
        #region Public-Methods

        /// <summary>
        /// Build the filter for a request. Explicit <c>fromUtc</c> or <c>toUtc</c> win over <c>range</c>; with neither,
        /// <c>range</c> (hour, day, week, month, quarter, year, all) sets the window from the server clock.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <returns>The filter.</returns>
        /// <exception cref="ArgumentNullException">ctx is null.</exception>
        /// <exception cref="InvalidInputException">A timestamp, <c>range</c>, <c>callKind</c>, or <c>success</c> is malformed, or
        /// <c>toUtc</c> is not after <c>fromUtc</c>.</exception>
        public static UsageFilter Build(HttpContextBase ctx)
        {
            if (ctx == null) throw new ArgumentNullException(nameof(ctx));
            ValidateRange(ctx);
            UsageFilter filter = new UsageFilter();
            long from = UnixMs(ListQueryParser.Utc(ctx, "fromUtc"));
            long to = UnixMs(ListQueryParser.Utc(ctx, "toUtc"));
            if (from > 0 && to > 0 && to <= from) throw InvalidInputException.ForField("toUtc", "Invalid", "toUtc must be after fromUtc.");
            string? range = Api.Query(ctx, "range");
            if (from == 0 && to == 0 && !String.IsNullOrWhiteSpace(range))
            {
                long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                long span = UsageWindow.NaturalSpanMs(range);
                if (span > 0)
                {
                    filter.FromUnixMs = nowMs - span;
                    filter.ToUnixMs = nowMs;
                }
            }
            else
            {
                filter.FromUnixMs = from;
                filter.ToUnixMs = to > 0 ? to - 1 : 0;
            }

            filter.EndpointName = Api.DecodedQuery(ctx, "endpoint");
            filter.Model = Api.DecodedQuery(ctx, "model");
            filter.SessionId = Api.DecodedQuery(ctx, "session");
            List<string> labels = Labels(Api.DecodedQuery(ctx, "label"));
            if (labels.Count > 0) filter.Labels = labels;
            List<SessionTag> tags = Tags(Api.DecodedQuery(ctx, "tag"));
            if (tags.Count > 0) filter.Tags = tags;

            string? callKind = Api.Query(ctx, "callKind");
            if (callKind != null)
            {
                if (!Enum.TryParse(callKind, true, out UsageCallKindEnum parsedKind)) throw InvalidInputException.ForField("callKind", "Invalid", "callKind is not a known call kind.");
                filter.CallKind = parsedKind;
            }

            filter.Success = ListQueryParser.Bool(ctx, "success");
            return filter;
        }

        /// <summary>
        /// Refuse a <c>range</c> that is not one of hour, day, week, month, quarter, year, or all (case-insensitive).
        /// An absent or blank <c>range</c> passes.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <exception cref="ArgumentNullException">ctx is null.</exception>
        /// <exception cref="InvalidInputException">The <c>range</c> is unknown (field <c>range</c>).</exception>
        public static void ValidateRange(HttpContextBase ctx)
        {
            if (ctx == null) throw new ArgumentNullException(nameof(ctx));
            string? range = Api.Query(ctx, "range");
            if (String.IsNullOrWhiteSpace(range)) return;
            if (UsageWindow.ParseRange(range, UsageRange.Day) == UsageRange.Day && !range.Trim().Equals("day", StringComparison.OrdinalIgnoreCase))
            {
                throw InvalidInputException.ForField("range", "Invalid", "range must be hour, day, week, month, quarter, year, or all.");
            }
        }

        /// <summary>
        /// Set a fixed-granularity window on the filter for a time series and return the bucket width. With explicit
        /// <c>fromUtc</c> and <c>toUtc</c> the window is theirs with about 90 buckets; otherwise <c>range</c> picks an
        /// aligned grid (60 one-minute buckets for the hour, 96 of 15 minutes for the day, and so on), and <c>all</c>
        /// spans from the oldest matching event to now.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="filter">The filter to adjust.</param>
        /// <param name="query">The usage query service.</param>
        /// <returns>The bucket width in milliseconds.</returns>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public static async Task<long> ResolveTimeseriesWindowAsync(HttpContextBase ctx, UsageFilter filter, UsageQueryService query)
        {
            if (ctx == null) throw new ArgumentNullException(nameof(ctx));
            if (filter == null) throw new ArgumentNullException(nameof(filter));
            if (query == null) throw new ArgumentNullException(nameof(query));
            long explicitFrom = UnixMs(ListQueryParser.Utc(ctx, "fromUtc"));
            long explicitTo = UnixMs(ListQueryParser.Utc(ctx, "toUtc"));
            if (explicitFrom > 0 && explicitTo > explicitFrom)
            {
                filter.FromUnixMs = explicitFrom;
                filter.ToUnixMs = explicitTo - 1;
                return UsageWindow.NiceBucketMs((explicitTo - explicitFrom) / 90L);
            }

            string? rangeKey = Api.Query(ctx, "range");
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            if (UsageWindow.ParseRange(rangeKey, UsageRange.Day) == UsageRange.All)
            {
                UsageWindow all = await query.ResolveWindowAsync(UsageRange.All, filter, now, CancellationToken.None).ConfigureAwait(false);
                filter.FromUnixMs = all.FromUnixMs;
                filter.ToUnixMs = all.ToUnixMs - 1;
                return all.BucketMs;
            }

            UsageWindow.Bucketing(rangeKey, out long bucketMs, out int count);
            long lastStart = (now / bucketMs) * bucketMs;
            long firstStart = lastStart - ((count - 1) * bucketMs);
            filter.FromUnixMs = firstStart;
            filter.ToUnixMs = lastStart + bucketMs - 1;
            return bucketMs;
        }

        /// <summary>
        /// An integer query parameter, or a fallback when absent.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="name">Parameter name.</param>
        /// <param name="fallback">Value when absent.</param>
        /// <returns>The value.</returns>
        /// <exception cref="InvalidInputException">The value is not an integer.</exception>
        public static int Int(HttpContextBase ctx, string name, int fallback)
        {
            return ListQueryParser.Int(ctx, name) ?? fallback;
        }

        #endregion

        #region Private-Methods

        private static long UnixMs(DateTime? utc)
        {
            return utc.HasValue ? new DateTimeOffset(utc.Value, TimeSpan.Zero).ToUnixTimeMilliseconds() : 0;
        }

        private static List<string> Labels(string? raw)
        {
            List<string> labels = new List<string>();
            if (String.IsNullOrWhiteSpace(raw)) return labels;
            foreach (string part in raw.Split(','))
            {
                if (SessionMetadataNormalizer.TryNormalizeLabel(part, out string normalized, out _) && !labels.Exists(l => String.Equals(l, normalized, StringComparison.OrdinalIgnoreCase)))
                {
                    labels.Add(normalized);
                }
            }

            return labels;
        }

        private static List<SessionTag> Tags(string? raw)
        {
            List<SessionTag> tags = new List<SessionTag>();
            if (String.IsNullOrWhiteSpace(raw)) return tags;
            foreach (string part in raw.Split(','))
            {
                if (SessionMetadataNormalizer.TryParseTag(part, out SessionTag? tag, out _) && tag != null) tags.Add(tag);
            }

            return tags;
        }

        #endregion
    }
}

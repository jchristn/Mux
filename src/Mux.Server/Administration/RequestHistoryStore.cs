namespace Mux.Server.Administration
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Text;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.Data.Sqlite;
    using Mux.Server.Models;

    /// <summary>
    /// Request history in <c>requests.db</c> (table <c>request_history</c>): insert, read, list with paging, delete one,
    /// delete by filter, summarize into time buckets, and prune by age and count. Hand-written SQLite SQL.
    /// <para>Thread safety: every member is safe to call concurrently.</para>
    /// </summary>
    public sealed class RequestHistoryStore
    {
        #region Public-Members

        /// <summary>
        /// The fields a list may sort by. The default is <c>createdUtc</c>.
        /// </summary>
        public static IReadOnlyList<string> SortFields { get; } = new List<string> { "createdUtc", "durationMs", "statusCode", "method", "path" };

        #endregion

        #region Private-Members

        private const string _Columns = "id, request_id, method, path, query, status_code, duration_ms, request_bytes, response_bytes, source_ip, user_agent, auth_scheme, is_relayed, created_utc, bodies_excluded, request_body_truncated, response_body_truncated";
        private readonly RequestsDatabase _Db;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="db">The open database.</param>
        /// <exception cref="ArgumentNullException">db is null.</exception>
        public RequestHistoryStore(RequestsDatabase db)
        {
            _Db = db ?? throw new ArgumentNullException(nameof(db));
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Insert an entry.
        /// </summary>
        /// <param name="entry">The entry; its id must be set.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>Task.</returns>
        /// <exception cref="ArgumentNullException">entry is null.</exception>
        public Task InsertAsync(RequestHistoryEntry entry, CancellationToken token)
        {
            if (entry == null) throw new ArgumentNullException(nameof(entry));
            return _Db.WriteAsync(async connection =>
            {
                await using SqliteCommand command = connection.CreateCommand();
                command.CommandText =
                    "INSERT OR REPLACE INTO request_history (" + _Columns + ", request_headers, response_headers, request_body, response_body) " +
                    "VALUES ($id, $rid, $method, $path, $query, $status, $duration, $reqBytes, $resBytes, $ip, $ua, $scheme, $relayed, $created, $excluded, $reqTrunc, $resTrunc, $reqHeaders, $resHeaders, $reqBody, $resBody);";
                command.Parameters.AddWithValue("$id", entry.Id);
                command.Parameters.AddWithValue("$rid", entry.RequestId ?? string.Empty);
                command.Parameters.AddWithValue("$method", entry.Method ?? string.Empty);
                command.Parameters.AddWithValue("$path", entry.Path ?? string.Empty);
                command.Parameters.AddWithValue("$query", entry.Query ?? string.Empty);
                command.Parameters.AddWithValue("$status", entry.StatusCode);
                command.Parameters.AddWithValue("$duration", entry.DurationMs);
                command.Parameters.AddWithValue("$reqBytes", entry.RequestBytes);
                command.Parameters.AddWithValue("$resBytes", entry.ResponseBytes);
                command.Parameters.AddWithValue("$ip", entry.SourceIp ?? string.Empty);
                command.Parameters.AddWithValue("$ua", entry.UserAgent ?? string.Empty);
                command.Parameters.AddWithValue("$scheme", entry.AuthScheme ?? string.Empty);
                command.Parameters.AddWithValue("$relayed", entry.IsRelayed ? 1 : 0);
                command.Parameters.AddWithValue("$created", RequestsDatabase.FormatUtc(entry.CreatedUtc));
                command.Parameters.AddWithValue("$excluded", entry.BodiesExcluded ? 1 : 0);
                command.Parameters.AddWithValue("$reqTrunc", entry.RequestBodyTruncated ? 1 : 0);
                command.Parameters.AddWithValue("$resTrunc", entry.ResponseBodyTruncated ? 1 : 0);
                command.Parameters.AddWithValue("$reqHeaders", FormatHeaders(entry.RequestHeaders));
                command.Parameters.AddWithValue("$resHeaders", FormatHeaders(entry.ResponseHeaders));
                command.Parameters.AddWithValue("$reqBody", entry.RequestBody ?? string.Empty);
                command.Parameters.AddWithValue("$resBody", entry.ResponseBody ?? string.Empty);
                return await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            }, token);
        }

        /// <summary>
        /// Read one entry with its headers and bodies.
        /// </summary>
        /// <param name="id">The entry id.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The entry, or null when not found.</returns>
        public async Task<RequestHistoryEntry?> ReadAsync(string id, CancellationToken token)
        {
            if (String.IsNullOrWhiteSpace(id)) return null;
            await using SqliteConnection connection = await _Db.OpenAsync(token).ConfigureAwait(false);
            await using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "SELECT " + _Columns + ", request_headers, response_headers, request_body, response_body FROM request_history WHERE id = $id;";
            command.Parameters.AddWithValue("$id", id);
            await using SqliteDataReader reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
            if (!await reader.ReadAsync(token).ConfigureAwait(false)) return null;
            RequestHistoryEntry entry = ReadSummary(reader);
            entry.RequestHeaders = ParseHeaders(reader.GetString(17));
            entry.ResponseHeaders = ParseHeaders(reader.GetString(18));
            entry.RequestBody = reader.GetString(19);
            entry.ResponseBody = reader.GetString(20);
            return entry;
        }

        /// <summary>
        /// List entries without headers or bodies.
        /// </summary>
        /// <param name="filter">The filter.</param>
        /// <param name="query">Paging and sorting; <see cref="ListQuery.SortBy"/> must be one of <see cref="SortFields"/> or null.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The page.</returns>
        /// <exception cref="ArgumentNullException">filter or query is null.</exception>
        public async Task<PagedResult<RequestHistoryEntry>> ListAsync(RequestHistoryFilter filter, ListQuery query, CancellationToken token)
        {
            if (filter == null) throw new ArgumentNullException(nameof(filter));
            if (query == null) throw new ArgumentNullException(nameof(query));
            SqlWhere where = Where(filter);
            PagedResult<RequestHistoryEntry> page = new PagedResult<RequestHistoryEntry> { PageNumber = query.PageNumber, PageSize = query.PageSize };
            await using SqliteConnection connection = await _Db.OpenAsync(token).ConfigureAwait(false);
            await using (SqliteCommand count = connection.CreateCommand())
            {
                count.CommandText = "SELECT COUNT(*) FROM request_history" + where.Sql() + ";";
                where.Bind(count);
                page.TotalCount = Convert.ToInt64(await count.ExecuteScalarAsync(token).ConfigureAwait(false), CultureInfo.InvariantCulture);
            }

            await using SqliteCommand select = connection.CreateCommand();
            select.CommandText = "SELECT " + _Columns + " FROM request_history" + where.Sql() +
                " ORDER BY " + SortColumn(query.SortBy) + (query.SortDirection == SortDirectionEnum.Ascending ? " ASC, id ASC" : " DESC, id DESC") +
                " LIMIT $limit OFFSET $offset;";
            where.Bind(select);
            select.Parameters.AddWithValue("$limit", query.PageSize);
            select.Parameters.AddWithValue("$offset", query.Offset);
            await using SqliteDataReader reader = await select.ExecuteReaderAsync(token).ConfigureAwait(false);
            while (await reader.ReadAsync(token).ConfigureAwait(false)) page.Items.Add(ReadSummary(reader));
            return page;
        }

        /// <summary>
        /// Delete one entry.
        /// </summary>
        /// <param name="id">The entry id.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>True when an entry was deleted.</returns>
        public async Task<bool> DeleteAsync(string id, CancellationToken token)
        {
            if (String.IsNullOrWhiteSpace(id)) return false;
            int deleted = await _Db.WriteAsync(async connection =>
            {
                await using SqliteCommand command = connection.CreateCommand();
                command.CommandText = "DELETE FROM request_history WHERE id = $id;";
                command.Parameters.AddWithValue("$id", id);
                return await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            }, token).ConfigureAwait(false);
            return deleted > 0;
        }

        /// <summary>
        /// Delete every entry the filter matches. An empty filter deletes everything.
        /// </summary>
        /// <param name="filter">The filter.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The number deleted.</returns>
        /// <exception cref="ArgumentNullException">filter is null.</exception>
        public Task<int> DeleteByFilterAsync(RequestHistoryFilter filter, CancellationToken token)
        {
            if (filter == null) throw new ArgumentNullException(nameof(filter));
            SqlWhere where = Where(filter);
            return _Db.WriteAsync(async connection =>
            {
                await using SqliteCommand command = connection.CreateCommand();
                command.CommandText = "DELETE FROM request_history" + where.Sql() + ";";
                where.Bind(command);
                return await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            }, token);
        }

        /// <summary>
        /// Summarize a range into fixed-width buckets. Every bucket of the range is returned, empty ones included.
        /// </summary>
        /// <param name="filter">The filter; its time members are replaced by the range.</param>
        /// <param name="fromUtc">Range start, UTC.</param>
        /// <param name="toUtc">Range end, UTC; must be after <paramref name="fromUtc"/>.</param>
        /// <param name="bucketMinutes">Bucket width in minutes, clamped to 1-10080. The range is capped at 2000 buckets.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The summary.</returns>
        /// <exception cref="ArgumentNullException">filter is null.</exception>
        /// <exception cref="ArgumentException">toUtc is not after fromUtc.</exception>
        public async Task<RequestHistorySummary> SummarizeAsync(RequestHistoryFilter filter, DateTime fromUtc, DateTime toUtc, int bucketMinutes, CancellationToken token)
        {
            if (filter == null) throw new ArgumentNullException(nameof(filter));
            if (toUtc <= fromUtc) throw new ArgumentException("The range end must be after its start.", nameof(toUtc));
            bucketMinutes = Math.Clamp(bucketMinutes, 1, 10080);
            long width = bucketMinutes * 60L;
            long bucketCount = Math.Min(2000, ((long)(toUtc - fromUtc).TotalSeconds + width - 1) / width);
            filter.FromUtc = fromUtc;
            filter.ToUtc = toUtc;
            SqlWhere where = Where(filter);

            Dictionary<long, RequestHistoryBucket> found = new Dictionary<long, RequestHistoryBucket>();
            await using (SqliteConnection connection = await _Db.OpenAsync(token).ConfigureAwait(false))
            {
                await using SqliteCommand command = connection.CreateCommand();
                command.CommandText =
                    "SELECT (CAST(strftime('%s', created_utc) AS INTEGER) - $from) / $width AS b, " +
                    "SUM(CASE WHEN status_code < 400 THEN 1 ELSE 0 END), SUM(CASE WHEN status_code >= 400 THEN 1 ELSE 0 END), AVG(duration_ms) " +
                    "FROM request_history" + where.Sql() + " GROUP BY b;";
                where.Bind(command);
                command.Parameters.AddWithValue("$from", new DateTimeOffset(DateTime.SpecifyKind(fromUtc, DateTimeKind.Utc)).ToUnixTimeSeconds());
                command.Parameters.AddWithValue("$width", width);
                await using SqliteDataReader reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
                while (await reader.ReadAsync(token).ConfigureAwait(false))
                {
                    long index = reader.GetInt64(0);
                    found[index] = new RequestHistoryBucket
                    {
                        SuccessCount = reader.IsDBNull(1) ? 0 : reader.GetInt64(1),
                        FailureCount = reader.IsDBNull(2) ? 0 : reader.GetInt64(2),
                        AverageDurationMs = reader.IsDBNull(3) ? 0 : reader.GetDouble(3)
                    };
                }
            }

            RequestHistorySummary summary = new RequestHistorySummary { FromUtc = fromUtc, ToUtc = toUtc, BucketMinutes = bucketMinutes };
            double weighted = 0;
            for (long i = 0; i < bucketCount; i++)
            {
                RequestHistoryBucket bucket = found.TryGetValue(i, out RequestHistoryBucket? hit) ? hit : new RequestHistoryBucket();
                bucket.BucketStartUtc = fromUtc.AddSeconds(i * width);
                bucket.BucketEndUtc = fromUtc.AddSeconds((i + 1) * width);
                summary.TotalSuccess += bucket.SuccessCount;
                summary.TotalFailure += bucket.FailureCount;
                weighted += bucket.AverageDurationMs * (bucket.SuccessCount + bucket.FailureCount);
                summary.Buckets.Add(bucket);
            }

            summary.TotalCount = summary.TotalSuccess + summary.TotalFailure;
            summary.AverageDurationMs = summary.TotalCount == 0 ? 0 : weighted / summary.TotalCount;
            return summary;
        }

        /// <summary>
        /// Delete entries older than the retention window and the oldest entries beyond the count limit.
        /// </summary>
        /// <param name="retentionDays">Days to keep.</param>
        /// <param name="maxEntries">Most entries to keep.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The number deleted.</returns>
        public Task<int> PruneAsync(int retentionDays, int maxEntries, CancellationToken token)
        {
            string cutoff = RequestsDatabase.FormatUtc(DateTime.UtcNow.AddDays(-Math.Max(0, retentionDays)));
            return _Db.WriteAsync(async connection =>
            {
                int deleted = 0;
                await using (SqliteCommand age = connection.CreateCommand())
                {
                    age.CommandText = "DELETE FROM request_history WHERE created_utc < $cutoff;";
                    age.Parameters.AddWithValue("$cutoff", cutoff);
                    deleted += await age.ExecuteNonQueryAsync(token).ConfigureAwait(false);
                }

                await using (SqliteCommand count = connection.CreateCommand())
                {
                    count.CommandText = "DELETE FROM request_history WHERE id IN (SELECT id FROM request_history ORDER BY created_utc DESC, id DESC LIMIT -1 OFFSET $keep);";
                    count.Parameters.AddWithValue("$keep", Math.Max(0, maxEntries));
                    deleted += await count.ExecuteNonQueryAsync(token).ConfigureAwait(false);
                }

                return deleted;
            }, token);
        }

        /// <summary>
        /// Format headers for storage as <c>Name: value</c> lines.
        /// </summary>
        /// <param name="headers">The headers; null is empty.</param>
        /// <returns>The text.</returns>
        public static string FormatHeaders(Dictionary<string, string>? headers)
        {
            if (headers == null || headers.Count == 0) return string.Empty;
            StringBuilder builder = new StringBuilder();
            foreach (KeyValuePair<string, string> header in headers)
            {
                if (builder.Length > 0) builder.Append('\n');
                builder.Append(header.Key).Append(": ").Append((header.Value ?? string.Empty).Replace('\n', ' ').Replace('\r', ' '));
            }

            return builder.ToString();
        }

        /// <summary>
        /// Parse headers stored by <see cref="FormatHeaders"/>.
        /// </summary>
        /// <param name="text">The stored text.</param>
        /// <returns>The headers, case-insensitive by name.</returns>
        public static Dictionary<string, string> ParseHeaders(string? text)
        {
            Dictionary<string, string> headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (String.IsNullOrEmpty(text)) return headers;
            foreach (string line in text.Split('\n'))
            {
                int colon = line.IndexOf(':');
                if (colon <= 0) continue;
                headers[line.Substring(0, colon)] = line.Substring(colon + 1).TrimStart();
            }

            return headers;
        }

        #endregion

        #region Private-Methods

        private static SqlWhere Where(RequestHistoryFilter filter)
        {
            SqlWhere where = new SqlWhere();
            where.Add("method = {0} COLLATE NOCASE", String.IsNullOrWhiteSpace(filter.Method) ? null : filter.Method.Trim());
            where.Add("status_code = {0}", filter.StatusCode);
            where.Add("status_code >= {0}", filter.StatusMin);
            where.Add("status_code <= {0}", filter.StatusMax);
            if (filter.Failed.HasValue) where.AddRaw(filter.Failed.Value ? "status_code >= 400" : "status_code < 400");
            where.Add("instr(lower(path), lower({0})) > 0", String.IsNullOrEmpty(filter.PathContains) ? null : filter.PathContains);
            where.Add("request_id = {0}", String.IsNullOrWhiteSpace(filter.RequestId) ? null : filter.RequestId.Trim());
            where.Add("is_relayed = {0}", filter.IsRelayed.HasValue ? (object)(filter.IsRelayed.Value ? 1 : 0) : null);
            where.Add("duration_ms >= {0}", filter.MinDurationMs);
            where.Add("duration_ms <= {0}", filter.MaxDurationMs);
            where.Add("created_utc >= {0}", filter.FromUtc.HasValue ? RequestsDatabase.FormatUtc(filter.FromUtc.Value) : null);
            where.Add("created_utc < {0}", filter.ToUtc.HasValue ? RequestsDatabase.FormatUtc(filter.ToUtc.Value) : null);
            return where;
        }

        private static string SortColumn(string? sortBy)
        {
            switch (sortBy)
            {
                case "durationMs": return "duration_ms";
                case "statusCode": return "status_code";
                case "method": return "method";
                case "path": return "path";
                default: return "created_utc";
            }
        }

        private static RequestHistoryEntry ReadSummary(SqliteDataReader reader)
        {
            return new RequestHistoryEntry
            {
                Id = reader.GetString(0),
                RequestId = reader.GetString(1),
                Method = reader.GetString(2),
                Path = reader.GetString(3),
                Query = reader.GetString(4),
                StatusCode = reader.GetInt32(5),
                DurationMs = reader.GetDouble(6),
                RequestBytes = reader.GetInt64(7),
                ResponseBytes = reader.GetInt64(8),
                SourceIp = reader.GetString(9),
                UserAgent = reader.GetString(10),
                AuthScheme = reader.GetString(11),
                IsRelayed = reader.GetInt64(12) != 0,
                CreatedUtc = RequestsDatabase.ParseUtc(reader.GetString(13)),
                BodiesExcluded = reader.GetInt64(14) != 0,
                RequestBodyTruncated = reader.GetInt64(15) != 0,
                ResponseBodyTruncated = reader.GetInt64(16) != 0
            };
        }

        #endregion
    }
}

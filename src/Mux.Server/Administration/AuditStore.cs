namespace Mux.Server.Administration
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.Data.Sqlite;
    using Mux.Server.Models;

    /// <summary>
    /// The audit log in <c>requests.db</c> (table <c>audit_records</c>): insert, read, list with paging, delete one,
    /// delete by filter, and prune by age. Hand-written SQLite SQL.
    /// <para>Thread safety: every member is safe to call concurrently.</para>
    /// </summary>
    public sealed class AuditStore
    {
        #region Public-Members

        /// <summary>
        /// The fields a list may sort by. The default is <c>createdUtc</c>.
        /// </summary>
        public static IReadOnlyList<string> SortFields { get; } = new List<string> { "createdUtc", "eventType", "result", "statusCode" };

        #endregion

        #region Private-Members

        private const string _Columns = "id, event_type, result, reason, request_id, trace_id, principal, auth_scheme, is_relayed, method, path, source_ip, status_code, resource, detail, created_utc";
        private readonly RequestsDatabase _Db;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="db">The open database.</param>
        /// <exception cref="ArgumentNullException">db is null.</exception>
        public AuditStore(RequestsDatabase db)
        {
            _Db = db ?? throw new ArgumentNullException(nameof(db));
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Insert a record.
        /// </summary>
        /// <param name="record">The record; its id must be set.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>Task.</returns>
        /// <exception cref="ArgumentNullException">record is null.</exception>
        public Task InsertAsync(AuditRecord record, CancellationToken token)
        {
            if (record == null) throw new ArgumentNullException(nameof(record));
            return _Db.WriteAsync(async connection =>
            {
                await using SqliteCommand command = connection.CreateCommand();
                command.CommandText = "INSERT OR REPLACE INTO audit_records (" + _Columns + ") VALUES ($id, $type, $result, $reason, $rid, $trace, $principal, $scheme, $relayed, $method, $path, $ip, $status, $resource, $detail, $created);";
                command.Parameters.AddWithValue("$id", record.Id);
                command.Parameters.AddWithValue("$type", record.EventType ?? string.Empty);
                command.Parameters.AddWithValue("$result", record.Result ?? string.Empty);
                command.Parameters.AddWithValue("$reason", record.Reason ?? string.Empty);
                command.Parameters.AddWithValue("$rid", record.RequestId ?? string.Empty);
                command.Parameters.AddWithValue("$trace", record.TraceId ?? string.Empty);
                command.Parameters.AddWithValue("$principal", record.Principal ?? string.Empty);
                command.Parameters.AddWithValue("$scheme", record.AuthScheme ?? string.Empty);
                command.Parameters.AddWithValue("$relayed", record.IsRelayed ? 1 : 0);
                command.Parameters.AddWithValue("$method", record.Method ?? string.Empty);
                command.Parameters.AddWithValue("$path", record.Path ?? string.Empty);
                command.Parameters.AddWithValue("$ip", record.SourceIp ?? string.Empty);
                command.Parameters.AddWithValue("$status", record.StatusCode);
                command.Parameters.AddWithValue("$resource", record.Resource ?? string.Empty);
                command.Parameters.AddWithValue("$detail", record.Detail ?? string.Empty);
                command.Parameters.AddWithValue("$created", RequestsDatabase.FormatUtc(record.CreatedUtc));
                return await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            }, token);
        }

        /// <summary>
        /// Read one record.
        /// </summary>
        /// <param name="id">The record id.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The record, or null when not found.</returns>
        public async Task<AuditRecord?> ReadAsync(string id, CancellationToken token)
        {
            if (String.IsNullOrWhiteSpace(id)) return null;
            await using SqliteConnection connection = await _Db.OpenAsync(token).ConfigureAwait(false);
            await using SqliteCommand command = connection.CreateCommand();
            command.CommandText = "SELECT " + _Columns + " FROM audit_records WHERE id = $id;";
            command.Parameters.AddWithValue("$id", id);
            await using SqliteDataReader reader = await command.ExecuteReaderAsync(token).ConfigureAwait(false);
            return await reader.ReadAsync(token).ConfigureAwait(false) ? Read(reader) : null;
        }

        /// <summary>
        /// List records.
        /// </summary>
        /// <param name="filter">The filter.</param>
        /// <param name="query">Paging and sorting; <see cref="ListQuery.SortBy"/> must be one of <see cref="SortFields"/> or null.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The page.</returns>
        /// <exception cref="ArgumentNullException">filter or query is null.</exception>
        public async Task<PagedResult<AuditRecord>> ListAsync(AuditFilter filter, ListQuery query, CancellationToken token)
        {
            if (filter == null) throw new ArgumentNullException(nameof(filter));
            if (query == null) throw new ArgumentNullException(nameof(query));
            SqlWhere where = Where(filter);
            PagedResult<AuditRecord> page = new PagedResult<AuditRecord> { PageNumber = query.PageNumber, PageSize = query.PageSize };
            await using SqliteConnection connection = await _Db.OpenAsync(token).ConfigureAwait(false);
            await using (SqliteCommand count = connection.CreateCommand())
            {
                count.CommandText = "SELECT COUNT(*) FROM audit_records" + where.Sql() + ";";
                where.Bind(count);
                page.TotalCount = Convert.ToInt64(await count.ExecuteScalarAsync(token).ConfigureAwait(false), CultureInfo.InvariantCulture);
            }

            await using SqliteCommand select = connection.CreateCommand();
            select.CommandText = "SELECT " + _Columns + " FROM audit_records" + where.Sql() +
                " ORDER BY " + SortColumn(query.SortBy) + (query.SortDirection == SortDirectionEnum.Ascending ? " ASC, id ASC" : " DESC, id DESC") +
                " LIMIT $limit OFFSET $offset;";
            where.Bind(select);
            select.Parameters.AddWithValue("$limit", query.PageSize);
            select.Parameters.AddWithValue("$offset", query.Offset);
            await using SqliteDataReader reader = await select.ExecuteReaderAsync(token).ConfigureAwait(false);
            while (await reader.ReadAsync(token).ConfigureAwait(false)) page.Items.Add(Read(reader));
            return page;
        }

        /// <summary>
        /// Delete one record.
        /// </summary>
        /// <param name="id">The record id.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>True when a record was deleted.</returns>
        public async Task<bool> DeleteAsync(string id, CancellationToken token)
        {
            if (String.IsNullOrWhiteSpace(id)) return false;
            int deleted = await _Db.WriteAsync(async connection =>
            {
                await using SqliteCommand command = connection.CreateCommand();
                command.CommandText = "DELETE FROM audit_records WHERE id = $id;";
                command.Parameters.AddWithValue("$id", id);
                return await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            }, token).ConfigureAwait(false);
            return deleted > 0;
        }

        /// <summary>
        /// Delete every record the filter matches. An empty filter deletes everything.
        /// </summary>
        /// <param name="filter">The filter.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The number deleted.</returns>
        /// <exception cref="ArgumentNullException">filter is null.</exception>
        public Task<int> DeleteByFilterAsync(AuditFilter filter, CancellationToken token)
        {
            if (filter == null) throw new ArgumentNullException(nameof(filter));
            SqlWhere where = Where(filter);
            return _Db.WriteAsync(async connection =>
            {
                await using SqliteCommand command = connection.CreateCommand();
                command.CommandText = "DELETE FROM audit_records" + where.Sql() + ";";
                where.Bind(command);
                return await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            }, token);
        }

        /// <summary>
        /// Delete records older than the retention window.
        /// </summary>
        /// <param name="retentionDays">Days to keep; values below 1 keep 1.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The number deleted.</returns>
        public Task<int> PruneAsync(int retentionDays, CancellationToken token)
        {
            string cutoff = RequestsDatabase.FormatUtc(DateTime.UtcNow.AddDays(-Math.Max(1, retentionDays)));
            return _Db.WriteAsync(async connection =>
            {
                await using SqliteCommand command = connection.CreateCommand();
                command.CommandText = "DELETE FROM audit_records WHERE created_utc < $cutoff;";
                command.Parameters.AddWithValue("$cutoff", cutoff);
                return await command.ExecuteNonQueryAsync(token).ConfigureAwait(false);
            }, token);
        }

        #endregion

        #region Private-Methods

        private static SqlWhere Where(AuditFilter filter)
        {
            SqlWhere where = new SqlWhere();
            string? type = String.IsNullOrWhiteSpace(filter.EventType) ? null : filter.EventType.Trim();
            if (type != null && type.EndsWith(".", StringComparison.Ordinal)) where.Add("substr(event_type, 1, length({0})) = {0}", type);
            else where.Add("event_type = {0}", type);
            where.Add("result = {0}", String.IsNullOrWhiteSpace(filter.Result) ? null : filter.Result.Trim());
            where.Add("source_ip = {0}", String.IsNullOrWhiteSpace(filter.SourceIp) ? null : filter.SourceIp.Trim());
            where.Add("request_id = {0}", String.IsNullOrWhiteSpace(filter.RequestId) ? null : filter.RequestId.Trim());
            where.Add("is_relayed = {0}", filter.IsRelayed.HasValue ? (object)(filter.IsRelayed.Value ? 1 : 0) : null);
            where.Add("created_utc >= {0}", filter.FromUtc.HasValue ? RequestsDatabase.FormatUtc(filter.FromUtc.Value) : null);
            where.Add("created_utc < {0}", filter.ToUtc.HasValue ? RequestsDatabase.FormatUtc(filter.ToUtc.Value) : null);
            return where;
        }

        private static string SortColumn(string? sortBy)
        {
            switch (sortBy)
            {
                case "eventType": return "event_type";
                case "result": return "result";
                case "statusCode": return "status_code";
                default: return "created_utc";
            }
        }

        private static AuditRecord Read(SqliteDataReader reader)
        {
            return new AuditRecord
            {
                Id = reader.GetString(0),
                EventType = reader.GetString(1),
                Result = reader.GetString(2),
                Reason = reader.GetString(3),
                RequestId = reader.GetString(4),
                TraceId = reader.GetString(5),
                Principal = reader.GetString(6),
                AuthScheme = reader.GetString(7),
                IsRelayed = reader.GetInt64(8) != 0,
                Method = reader.GetString(9),
                Path = reader.GetString(10),
                SourceIp = reader.GetString(11),
                StatusCode = reader.GetInt32(12),
                Resource = reader.GetString(13),
                Detail = reader.GetString(14),
                CreatedUtc = RequestsDatabase.ParseUtc(reader.GetString(15))
            };
        }

        #endregion
    }
}

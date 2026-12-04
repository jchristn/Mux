namespace Mux.Server.Administration
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.IO;
    using System.Threading;
    using System.Threading.Tasks;
    using Microsoft.Data.Sqlite;

    /// <summary>
    /// The local server's <c>requests.db</c> (SQLite, in the active configuration directory): request history and the
    /// audit log. It opens the file in WAL mode with a busy timeout, applies the versioned <see cref="Migrations"/>
    /// recorded in <c>schema_version</c>, and serializes this process's writes so two writers never race a transaction
    /// upgrade. Several processes may open the same file; SQLite's locking and the busy timeout arbitrate between them.
    /// <para>Thread safety: every member is safe to call concurrently.</para>
    /// </summary>
    public sealed class RequestsDatabase : IDisposable
    {
        #region Public-Members

        /// <summary>
        /// The database file name inside the configuration directory.
        /// </summary>
        public const string FileName = "requests.db";

        /// <summary>
        /// Every schema step, in version order. Version 1 creates <c>request_history</c> and <c>audit_records</c>.
        /// </summary>
        public static IReadOnlyList<SchemaMigration> Migrations { get; } = BuildMigrations();

        /// <summary>
        /// The full path of the database file.
        /// </summary>
        public string DatabasePath { get; }

        /// <summary>
        /// The schema version after opening: the highest applied migration.
        /// </summary>
        public int SchemaVersion { get; private set; }

        #endregion

        #region Private-Members

        private readonly string _ConnectionString;
        private readonly SemaphoreSlim _WriteGate = new SemaphoreSlim(1, 1);
        private SqliteConnection? _KeepAlive;
        private bool _Disposed;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Open (creating when missing) the database and apply pending migrations.
        /// </summary>
        /// <param name="databasePath">The database file path.</param>
        /// <param name="logger">Optional sink; each applied migration is logged.</param>
        /// <exception cref="ArgumentException">databasePath is blank.</exception>
        /// <exception cref="SqliteException">The file cannot be opened or migrated.</exception>
        public RequestsDatabase(string databasePath, Action<string>? logger = null)
        {
            if (String.IsNullOrWhiteSpace(databasePath)) throw new ArgumentException("A database path is required.", nameof(databasePath));
            DatabasePath = Path.GetFullPath(databasePath);
            string? directory = Path.GetDirectoryName(DatabasePath);
            if (!String.IsNullOrEmpty(directory)) Directory.CreateDirectory(directory);

            // Pooling is off: the keep-alive connection holds WAL open, and a pooled handle would keep the file locked
            // after disposal, which on Windows blocks deleting a test's configuration directory.
            SqliteConnectionStringBuilder builder = new SqliteConnectionStringBuilder
            {
                DataSource = DatabasePath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Cache = SqliteCacheMode.Default,
                Pooling = false
            };
            _ConnectionString = builder.ToString();

            _KeepAlive = new SqliteConnection(_ConnectionString);
            _KeepAlive.Open();
            Pragmas(_KeepAlive, true);
            SchemaVersion = Migrate(_KeepAlive, logger);
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Open a connection with the per-connection pragmas applied. The caller disposes it.
        /// </summary>
        /// <param name="token">Cancellation token.</param>
        /// <returns>An open connection.</returns>
        /// <exception cref="ObjectDisposedException">The database was disposed.</exception>
        public async Task<SqliteConnection> OpenAsync(CancellationToken token)
        {
            if (_Disposed) throw new ObjectDisposedException(nameof(RequestsDatabase));
            SqliteConnection connection = new SqliteConnection(_ConnectionString);
            await connection.OpenAsync(token).ConfigureAwait(false);
            Pragmas(connection, false);
            return connection;
        }

        /// <summary>
        /// Run a write under this process's write gate.
        /// </summary>
        /// <typeparam name="T">The result type.</typeparam>
        /// <param name="write">The write; it receives an open connection.</param>
        /// <param name="token">Cancellation token.</param>
        /// <returns>The write's result.</returns>
        /// <exception cref="ArgumentNullException">write is null.</exception>
        public async Task<T> WriteAsync<T>(Func<SqliteConnection, Task<T>> write, CancellationToken token)
        {
            if (write == null) throw new ArgumentNullException(nameof(write));
            await _WriteGate.WaitAsync(token).ConfigureAwait(false);
            try
            {
                await using SqliteConnection connection = await OpenAsync(token).ConfigureAwait(false);
                return await write(connection).ConfigureAwait(false);
            }
            finally
            {
                _WriteGate.Release();
            }
        }

        /// <summary>
        /// Format a UTC time as stored: ISO 8601 with milliseconds and <c>Z</c>, which sorts as text.
        /// </summary>
        /// <param name="utc">The time; a non-UTC kind is converted.</param>
        /// <returns>The text.</returns>
        public static string FormatUtc(DateTime utc)
        {
            DateTime value = utc.Kind == DateTimeKind.Utc ? utc : utc.ToUniversalTime();
            return value.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);
        }

        /// <summary>
        /// Parse a stored UTC time.
        /// </summary>
        /// <param name="text">The stored text.</param>
        /// <returns>The UTC time, or <see cref="DateTime.MinValue"/> when unparseable.</returns>
        public static DateTime ParseUtc(string? text)
        {
            if (DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime value)) return value;
            return DateTime.MinValue;
        }

        /// <summary>
        /// Close the keep-alive connection.
        /// </summary>
        public void Dispose()
        {
            if (_Disposed) return;
            _Disposed = true;
            try { _KeepAlive?.Dispose(); } catch (Exception) { }
            _KeepAlive = null;
            _WriteGate.Dispose();
        }

        #endregion

        #region Private-Methods

        private static void Pragmas(SqliteConnection connection, bool wal)
        {
            using SqliteCommand command = connection.CreateCommand();
            command.CommandText = wal
                ? "PRAGMA journal_mode=WAL; PRAGMA synchronous=NORMAL; PRAGMA busy_timeout=5000;"
                : "PRAGMA synchronous=NORMAL; PRAGMA busy_timeout=5000;";
            command.ExecuteNonQuery();
        }

        private static int Migrate(SqliteConnection connection, Action<string>? logger)
        {
            using (SqliteCommand create = connection.CreateCommand())
            {
                create.CommandText = "CREATE TABLE IF NOT EXISTS schema_version (version INTEGER NOT NULL PRIMARY KEY, description TEXT NOT NULL, applied_utc TEXT NOT NULL);";
                create.ExecuteNonQuery();
            }

            int current = CurrentVersion(connection);
            foreach (SchemaMigration migration in Migrations)
            {
                if (migration.Version <= current) continue;
                using SqliteTransaction transaction = connection.BeginTransaction();
                foreach (string statement in migration.Statements)
                {
                    using SqliteCommand step = connection.CreateCommand();
                    step.Transaction = transaction;
                    step.CommandText = statement;
                    step.ExecuteNonQuery();
                }

                using (SqliteCommand record = connection.CreateCommand())
                {
                    record.Transaction = transaction;
                    record.CommandText = "INSERT OR IGNORE INTO schema_version (version, description, applied_utc) VALUES ($v, $d, $t);";
                    record.Parameters.AddWithValue("$v", migration.Version);
                    record.Parameters.AddWithValue("$d", migration.Description);
                    record.Parameters.AddWithValue("$t", FormatUtc(DateTime.UtcNow));
                    record.ExecuteNonQuery();
                }

                transaction.Commit();
                current = migration.Version;
                logger?.Invoke("[MuxServer] requests.db migrated to version " + migration.Version + ": " + migration.Description);
            }

            return CurrentVersion(connection);
        }

        private static int CurrentVersion(SqliteConnection connection)
        {
            using SqliteCommand read = connection.CreateCommand();
            read.CommandText = "SELECT COALESCE(MAX(version), 0) FROM schema_version;";
            object? value = read.ExecuteScalar();
            return value == null || value == DBNull.Value ? 0 : Convert.ToInt32(value, CultureInfo.InvariantCulture);
        }

        private static List<SchemaMigration> BuildMigrations()
        {
            return new List<SchemaMigration>
            {
                new SchemaMigration(1, "Request history and audit records", new List<string>
                {
                    "CREATE TABLE IF NOT EXISTS request_history (\n" +
                    "    id TEXT NOT NULL PRIMARY KEY,\n" +
                    "    request_id TEXT NOT NULL,\n" +
                    "    method TEXT NOT NULL,\n" +
                    "    path TEXT NOT NULL,\n" +
                    "    query TEXT NOT NULL,\n" +
                    "    status_code INTEGER NOT NULL,\n" +
                    "    duration_ms REAL NOT NULL,\n" +
                    "    request_bytes INTEGER NOT NULL,\n" +
                    "    response_bytes INTEGER NOT NULL,\n" +
                    "    source_ip TEXT NOT NULL,\n" +
                    "    user_agent TEXT NOT NULL,\n" +
                    "    auth_scheme TEXT NOT NULL,\n" +
                    "    is_relayed INTEGER NOT NULL,\n" +
                    "    request_headers TEXT NOT NULL,\n" +
                    "    response_headers TEXT NOT NULL,\n" +
                    "    request_body TEXT NOT NULL,\n" +
                    "    response_body TEXT NOT NULL,\n" +
                    "    request_body_truncated INTEGER NOT NULL,\n" +
                    "    response_body_truncated INTEGER NOT NULL,\n" +
                    "    bodies_excluded INTEGER NOT NULL,\n" +
                    "    created_utc TEXT NOT NULL\n" +
                    ")",
                    "CREATE INDEX IF NOT EXISTS ix_request_history_created ON request_history (created_utc)",
                    "CREATE INDEX IF NOT EXISTS ix_request_history_request ON request_history (request_id)",
                    "CREATE TABLE IF NOT EXISTS audit_records (\n" +
                    "    id TEXT NOT NULL PRIMARY KEY,\n" +
                    "    event_type TEXT NOT NULL,\n" +
                    "    result TEXT NOT NULL,\n" +
                    "    reason TEXT NOT NULL,\n" +
                    "    request_id TEXT NOT NULL,\n" +
                    "    trace_id TEXT NOT NULL,\n" +
                    "    principal TEXT NOT NULL,\n" +
                    "    auth_scheme TEXT NOT NULL,\n" +
                    "    is_relayed INTEGER NOT NULL,\n" +
                    "    method TEXT NOT NULL,\n" +
                    "    path TEXT NOT NULL,\n" +
                    "    source_ip TEXT NOT NULL,\n" +
                    "    status_code INTEGER NOT NULL,\n" +
                    "    resource TEXT NOT NULL,\n" +
                    "    detail TEXT NOT NULL,\n" +
                    "    created_utc TEXT NOT NULL\n" +
                    ")",
                    "CREATE INDEX IF NOT EXISTS ix_audit_records_created ON audit_records (created_utc)",
                    "CREATE INDEX IF NOT EXISTS ix_audit_records_event ON audit_records (event_type, created_utc)"
                })
            };
        }

        #endregion
    }
}

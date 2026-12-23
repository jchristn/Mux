namespace Mux.Core.Telemetry
{
    using System;
    using System.Globalization;
    using Microsoft.Data.Sqlite;

    /// <summary>
    /// Brings an existing usage database up to the current schema. Every step is additive (a new nullable column)
    /// and idempotent, so several processes opening the same database at once (the terminal, the tray agent, the
    /// desktop app) can all run it safely: a column that already exists is skipped, and a concurrent ALTER that wins
    /// the race is tolerated. Versions: 2 adds <c>applied_effort</c>; 3 adds <c>routing_rule</c>.
    /// </summary>
    internal static class UsageSchemaMigrator
    {
        #region Internal-Methods

        /// <summary>
        /// Record the schema version of a new database, or migrate an older one.
        /// </summary>
        /// <param name="connection">An open connection whose schema was just created if missing.</param>
        /// <param name="currentVersion">The version this build writes.</param>
        internal static void Migrate(SqliteConnection connection, int currentVersion)
        {
            long existing;
            using (SqliteCommand read = connection.CreateCommand())
            {
                read.CommandText = "SELECT version FROM schema_version LIMIT 1;";
                object? value = read.ExecuteScalar();
                existing = value == null || value == DBNull.Value ? -1L : Convert.ToInt64(value, CultureInfo.InvariantCulture);
            }

            if (existing < 0)
            {
                using SqliteCommand insert = connection.CreateCommand();
                insert.CommandText = "INSERT INTO schema_version (version) VALUES ($v);";
                insert.Parameters.AddWithValue("$v", currentVersion);
                insert.ExecuteNonQuery();
                return;
            }

            if (existing >= currentVersion) return;
            if (existing < 2) AddColumn(connection, "applied_effort");
            if (existing < 3) AddColumn(connection, "routing_rule");

            using SqliteCommand bump = connection.CreateCommand();
            bump.CommandText = "UPDATE schema_version SET version = $v WHERE version < $v;";
            bump.Parameters.AddWithValue("$v", currentVersion);
            bump.ExecuteNonQuery();
        }

        /// <summary>
        /// Whether a table has a column.
        /// </summary>
        internal static bool HasColumn(SqliteConnection connection, string table, string column)
        {
            using SqliteCommand info = connection.CreateCommand();
            info.CommandText = "PRAGMA table_info(" + table + ");";
            using SqliteDataReader reader = info.ExecuteReader();
            while (reader.Read())
            {
                if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase)) return true;
            }

            return false;
        }

        #endregion

        #region Private-Methods

        private static void AddColumn(SqliteConnection connection, string column)
        {
            if (HasColumn(connection, "usage_events", column)) return;
            try
            {
                using SqliteCommand alter = connection.CreateCommand();
                alter.CommandText = "ALTER TABLE usage_events ADD COLUMN " + column + " TEXT;";
                alter.ExecuteNonQuery();
            }
            catch (SqliteException) when (HasColumn(connection, "usage_events", column))
            {
                // Another process added the column first.
            }
        }

        #endregion
    }
}

namespace Mux.Server.Administration
{
    using System;
    using System.Collections.Generic;
    using Microsoft.Data.Sqlite;

    /// <summary>
    /// Accumulates the clauses and parameters of a SQL <c>WHERE</c> for the hand-written queries of
    /// <see cref="RequestHistoryStore"/> and <see cref="AuditStore"/>. Values are always bound as parameters.
    /// <para>Thread safety: not thread safe; build one per query.</para>
    /// </summary>
    public sealed class SqlWhere
    {
        #region Private-Members

        private readonly List<string> _Clauses = new List<string>();
        private readonly List<KeyValuePair<string, object>> _Parameters = new List<KeyValuePair<string, object>>();

        #endregion

        #region Public-Methods

        /// <summary>
        /// Add a clause with one bound value. The clause names the parameter as <c>{0}</c>.
        /// </summary>
        /// <param name="clauseFormat">The clause, for example <c>status_code = {0}</c>.</param>
        /// <param name="value">The value; null skips the clause.</param>
        public void Add(string clauseFormat, object? value)
        {
            if (value == null) return;
            string name = "$p" + _Parameters.Count;
            _Clauses.Add(String.Format(System.Globalization.CultureInfo.InvariantCulture, clauseFormat, name));
            _Parameters.Add(new KeyValuePair<string, object>(name, value));
        }

        /// <summary>
        /// Add a clause without parameters.
        /// </summary>
        /// <param name="clause">The clause.</param>
        public void AddRaw(string clause)
        {
            if (!String.IsNullOrWhiteSpace(clause)) _Clauses.Add(clause);
        }

        /// <summary>
        /// The <c>WHERE ...</c> text, or empty when there are no clauses.
        /// </summary>
        /// <returns>The text, with a leading space when not empty.</returns>
        public string Sql()
        {
            return _Clauses.Count == 0 ? String.Empty : " WHERE " + String.Join(" AND ", _Clauses);
        }

        /// <summary>
        /// Bind the parameters to a command.
        /// </summary>
        /// <param name="command">The command.</param>
        /// <exception cref="ArgumentNullException">command is null.</exception>
        public void Bind(SqliteCommand command)
        {
            if (command == null) throw new ArgumentNullException(nameof(command));
            foreach (KeyValuePair<string, object> parameter in _Parameters) command.Parameters.AddWithValue(parameter.Key, parameter.Value);
        }

        #endregion
    }
}

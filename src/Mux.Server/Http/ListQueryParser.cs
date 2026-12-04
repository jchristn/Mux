namespace Mux.Server.Http
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using Mux.Server.Exceptions;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// Parses the common list query (<c>pageNumber</c>, <c>pageSize</c>, <c>sortBy</c>, <c>sortDir</c>, <c>fromUtc</c>,
    /// <c>toUtc</c>, <c>q</c>) and typed query values, answering malformed values with a 400 that names the field. The
    /// same conventions as Mux Cloud's <c>ListQueryParser</c>.
    /// <para>Thread safety: stateless.</para>
    /// </summary>
    public static class ListQueryParser
    {
        #region Public-Methods

        /// <summary>
        /// Parse the list query.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="sortFields">The fields <c>sortBy</c> accepts; empty or null rejects any <c>sortBy</c>.</param>
        /// <returns>The query.</returns>
        /// <exception cref="InvalidInputException">A value is malformed.</exception>
        public static ListQuery Parse(HttpContextBase ctx, IReadOnlyCollection<string>? sortFields)
        {
            if (ctx == null) throw new ArgumentNullException(nameof(ctx));
            ListQuery query = new ListQuery();
            int? number = Int(ctx, "pageNumber");
            if (number.HasValue) query.PageNumber = number.Value;
            int? size = Int(ctx, "pageSize");
            if (size.HasValue) query.PageSize = size.Value;

            string? sortBy = Api.Query(ctx, "sortBy");
            if (sortBy != null)
            {
                string? match = null;
                if (sortFields != null)
                {
                    foreach (string field in sortFields)
                    {
                        if (String.Equals(field, sortBy, StringComparison.OrdinalIgnoreCase)) match = field;
                    }
                }

                if (match == null)
                {
                    string allowed = sortFields == null ? String.Empty : String.Join(", ", sortFields);
                    throw InvalidInputException.ForField("sortBy", "UnsupportedSort", "sortBy must be one of: " + (allowed.Length == 0 ? "(none)" : allowed) + ".", new Dictionary<string, string> { { "allowed", allowed } });
                }

                query.SortBy = match;
            }

            string? direction = Api.Query(ctx, "sortDir");
            if (direction != null)
            {
                if (direction.Equals("asc", StringComparison.OrdinalIgnoreCase)) query.SortDirection = SortDirectionEnum.Ascending;
                else if (direction.Equals("desc", StringComparison.OrdinalIgnoreCase)) query.SortDirection = SortDirectionEnum.Descending;
                else throw InvalidInputException.ForField("sortDir", "Invalid", "sortDir must be asc or desc.");
            }

            query.FromUtc = Utc(ctx, "fromUtc");
            query.ToUtc = Utc(ctx, "toUtc");
            if (query.FromUtc.HasValue && query.ToUtc.HasValue && query.ToUtc.Value <= query.FromUtc.Value)
            {
                throw InvalidInputException.ForField("toUtc", "Invalid", "toUtc must be after fromUtc.");
            }

            string? q = Api.Query(ctx, "q");
            query.Q = String.IsNullOrWhiteSpace(q) ? null : q.Trim();
            return query;
        }

        /// <summary>
        /// An integer query value, or null when absent.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="name">Parameter name.</param>
        /// <returns>The value or null.</returns>
        /// <exception cref="InvalidInputException">The value is not an integer.</exception>
        public static int? Int(HttpContextBase ctx, string name)
        {
            string? value = Api.Query(ctx, name);
            if (value == null) return null;
            if (!Int32.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)) throw InvalidInputException.ForField(name, "Invalid", name + " must be an integer.");
            return parsed;
        }

        /// <summary>
        /// A boolean query value, or null when absent.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="name">Parameter name.</param>
        /// <returns>The value or null.</returns>
        /// <exception cref="InvalidInputException">The value is not true or false.</exception>
        public static bool? Bool(HttpContextBase ctx, string name)
        {
            string? value = Api.Query(ctx, name);
            if (value == null) return null;
            if (!Boolean.TryParse(value, out bool parsed)) throw InvalidInputException.ForField(name, "Invalid", name + " must be true or false.");
            return parsed;
        }

        /// <summary>
        /// An ISO 8601 UTC query value, or null when absent.
        /// </summary>
        /// <param name="ctx">The request.</param>
        /// <param name="name">Parameter name.</param>
        /// <returns>The value or null.</returns>
        /// <exception cref="InvalidInputException">The value is not an ISO 8601 timestamp.</exception>
        public static DateTime? Utc(HttpContextBase ctx, string name)
        {
            string? value = Api.DecodedQuery(ctx, name);
            if (value == null) return null;
            if (!DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime parsed))
            {
                throw InvalidInputException.ForField(name, "InvalidTimestamp", name + " must be an ISO 8601 timestamp.");
            }

            return DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
        }

        #endregion
    }
}

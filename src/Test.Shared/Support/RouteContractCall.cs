namespace Test.Shared.Support
{
    using System;
    using System.Collections.Generic;

    /// <summary>
    /// The inputs of one valid call to a REST operation, built by a route contract fixture: the path values, the query
    /// string, and the JSON body.
    /// <para>Thread safety: not thread safe; one case owns one call.</para>
    /// </summary>
    public sealed class RouteContractCall
    {
        #region Public-Members

        /// <summary>Path template values by parameter name, for example <c>id</c>. Never null.</summary>
        public Dictionary<string, string> PathValues { get; } = new Dictionary<string, string>(StringComparer.Ordinal);

        /// <summary>The query string without the leading <c>?</c>, or null for none.</summary>
        public string? Query { get; set; }

        /// <summary>The JSON request body, or null for none.</summary>
        public string? Body { get; set; }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Set a path value and return this call.
        /// </summary>
        /// <param name="name">Parameter name.</param>
        /// <param name="value">Value; it is URL-encoded when the path is built.</param>
        /// <returns>This call.</returns>
        public RouteContractCall Path(string name, string value)
        {
            PathValues[name] = value;
            return this;
        }

        /// <summary>
        /// Set the query string and return this call.
        /// </summary>
        /// <param name="query">The query without the leading <c>?</c>.</param>
        /// <returns>This call.</returns>
        public RouteContractCall WithQuery(string query)
        {
            Query = query;
            return this;
        }

        /// <summary>
        /// Set the JSON body and return this call.
        /// </summary>
        /// <param name="json">The body.</param>
        /// <returns>This call.</returns>
        public RouteContractCall WithBody(string json)
        {
            Body = json;
            return this;
        }

        #endregion
    }
}

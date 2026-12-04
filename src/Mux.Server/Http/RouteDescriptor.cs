namespace Mux.Server.Http
{
    using System;
    using WatsonWebserver.Core;

    /// <summary>
    /// One registered REST route: method, path template, whether it needs authentication, its operation class, and its
    /// OpenAPI operation id.
    /// </summary>
    public sealed class RouteDescriptor
    {
        #region Public-Members

        /// <summary>
        /// HTTP method.
        /// </summary>
        public HttpMethod Method { get; }

        /// <summary>
        /// Path template, for example <c>/v3.0/api/endpoints/{id}</c>. Never null.
        /// </summary>
        public string Path { get; }

        /// <summary>
        /// True for a post-authentication route; false for the few anonymous ones (health, sign-in).
        /// </summary>
        public bool Authenticated { get; }

        /// <summary>
        /// The operation class.
        /// </summary>
        public RouteOperationEnum Operation { get; }

        /// <summary>
        /// The OpenAPI operation id, or empty when the route has none.
        /// </summary>
        public string OperationId { get; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="method">HTTP method.</param>
        /// <param name="path">Path template.</param>
        /// <param name="authenticated">Whether the route needs authentication.</param>
        /// <param name="operation">Operation class.</param>
        /// <param name="operationId">OpenAPI operation id; null becomes empty.</param>
        /// <exception cref="ArgumentNullException">path is null.</exception>
        public RouteDescriptor(HttpMethod method, string path, bool authenticated, RouteOperationEnum operation, string? operationId)
        {
            Path = path ?? throw new ArgumentNullException(nameof(path));
            Method = method;
            Authenticated = authenticated;
            Operation = operation;
            OperationId = operationId ?? String.Empty;
        }

        #endregion
    }
}

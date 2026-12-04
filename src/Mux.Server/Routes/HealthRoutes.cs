namespace Mux.Server.Routes
{
    using System;
    using System.Diagnostics;
    using System.Threading.Tasks;
    using Mux.Server.Http;
    using Mux.Server.Models;
    using WatsonWebserver.Core;

    /// <summary>
    /// The anonymous health route: liveness, product version, the API version, and the feature list clients use for
    /// capability checks.
    /// </summary>
    public sealed class HealthRoutes
    {
        #region Private-Members

        private readonly string _Version;
        private readonly DateTime _StartUtc;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="version">Product version; null becomes empty.</param>
        /// <param name="startUtc">Server start time.</param>
        public HealthRoutes(string version, DateTime startUtc)
        {
            _Version = version ?? string.Empty;
            _StartUtc = startUtc;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Register routes.
        /// </summary>
        /// <param name="routes">The route builder.</param>
        /// <exception cref="ArgumentNullException">routes is null.</exception>
        public void Register(RouteBuilder routes)
        {
            if (routes == null) throw new ArgumentNullException(nameof(routes));
            routes.AddAnonymous(HttpMethod.GET, "/v3.0/api/health", RouteOperationEnum.Read, Documentation.HealthApiDoc.Get, GetAsync);
        }

        #endregion

        #region Private-Methods

        private Task GetAsync(HttpContextBase ctx)
        {
            TimeSpan uptime = DateTime.UtcNow - _StartUtc;
            HealthResponse response = new HealthResponse
            {
                Version = _Version,
                Pid = Environment.ProcessId,
                StartedUtc = _StartUtc,
                Uptime = uptime.ToString(@"d\.hh\:mm\:ss"),
                TimestampUtc = DateTime.UtcNow
            };
            return Api.OkAsync(ctx, response);
        }

        #endregion
    }
}

namespace Test.Shared.Support
{
    using System;
    using System.Collections.Generic;
    using System.Net;
    using System.Net.Sockets;
    using System.Threading;
    using System.Threading.Tasks;

    /// <summary>
    /// The inputs the generated route contract cases (see <c>RestRouteContractSuite</c>) need beyond the route table
    /// and the OpenAPI document: per operation, how to build one valid call (create the record it addresses, choose a
    /// body), and the operations a test must never call. An operation without a fixture is called with no path values,
    /// no query, and no body, so any operation with a path parameter, a request body, or a <c>workingDirectory</c>
    /// query needs one; the suite fails for an operation that has neither a fixture nor an exclusion, and for a
    /// fixture or exclusion naming an operation the route table no longer has.
    /// <para>Thread safety: <see cref="Create"/> returns a new dictionary per call.</para>
    /// </summary>
    public static class RouteContractFixtures
    {
        #region Public-Members

        /// <summary>
        /// Operations whose valid call is never made by a test, with the reason. Their anonymous, malformed-body, and
        /// unknown-id cases still run. Keep each entry commented; the suite fails for an entry the route table lacks.
        /// </summary>
        public static readonly IReadOnlyDictionary<string, string> Excluded = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            // Asks the host process to restart (mux serve exits with code 75): it would end the test host's server, or
            // with no restart hook answer 409 without exercising the success contract.
            ["restartServer"] = "restarts the server process"
        };

        #endregion

        #region Public-Methods

        /// <summary>
        /// Build the fixtures by operation id.
        /// </summary>
        /// <returns>A new dictionary.</returns>
        public static Dictionary<string, Func<RouteContractContext, CancellationToken, Task<RouteContractCall>>> Create()
        {
            Dictionary<string, Func<RouteContractContext, CancellationToken, Task<RouteContractCall>>> fixtures = new Dictionary<string, Func<RouteContractContext, CancellationToken, Task<RouteContractCall>>>(StringComparer.Ordinal);
            RouteContractRecordFixtures.Add(fixtures);
            RouteContractRuntimeFixtures.Add(fixtures);
            return fixtures;
        }

        /// <summary>
        /// A loopback URL nothing listens on, for routes that must fail to reach a server quickly.
        /// </summary>
        /// <returns>For example <c>http://127.0.0.1:53121</c>.</returns>
        public static string ClosedLoopbackUrl()
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return "http://127.0.0.1:" + port;
        }

        #endregion
    }
}

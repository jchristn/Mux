namespace Mux.Server.Http
{
    using System;
    using System.Collections.Generic;
    using WatsonWebserver.Core;

    /// <summary>
    /// The one table mapping every REST route to its operation class (AUTH-10), filled as routes register. Audit, request
    /// history, OpenAPI, and the route contract tests read it.
    /// <para>Thread safety: safe to call concurrently.</para>
    /// </summary>
    public sealed class RouteOperationMap
    {
        #region Public-Members

        /// <summary>
        /// Every registered route, in registration order.
        /// </summary>
        public IReadOnlyList<RouteDescriptor> All
        {
            get
            {
                lock (_Lock)
                {
                    return new List<RouteDescriptor>(_Routes);
                }
            }
        }

        #endregion

        #region Private-Members

        private readonly object _Lock = new object();
        private readonly List<RouteDescriptor> _Routes = new List<RouteDescriptor>();

        #endregion

        #region Public-Methods

        /// <summary>
        /// Record a route.
        /// </summary>
        /// <param name="route">The route.</param>
        /// <exception cref="ArgumentNullException">route is null.</exception>
        /// <exception cref="InvalidOperationException">The method and path are already registered.</exception>
        public void Add(RouteDescriptor route)
        {
            if (route == null) throw new ArgumentNullException(nameof(route));
            lock (_Lock)
            {
                foreach (RouteDescriptor existing in _Routes)
                {
                    if (existing.Method == route.Method && String.Equals(existing.Path, route.Path, StringComparison.Ordinal))
                    {
                        throw new InvalidOperationException("Route " + route.Method + " " + route.Path + " is registered twice.");
                    }
                }

                _Routes.Add(route);
            }
        }

        /// <summary>
        /// The route registered for a method and template, or null.
        /// </summary>
        /// <param name="method">HTTP method.</param>
        /// <param name="path">Path template.</param>
        /// <returns>The route or null.</returns>
        public RouteDescriptor? Find(HttpMethod method, string path)
        {
            lock (_Lock)
            {
                foreach (RouteDescriptor route in _Routes)
                {
                    if (route.Method == method && String.Equals(route.Path, path, StringComparison.Ordinal)) return route;
                }
            }

            return null;
        }

        #endregion
    }
}

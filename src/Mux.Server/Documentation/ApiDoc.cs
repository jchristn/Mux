namespace Mux.Server.Documentation
{
    using System;
    using WatsonWebserver;

    /// <summary>
    /// Entry point for mux's OpenAPI 3.0 documentation. The document is assembled by
    /// <see cref="ApiDocConfiguration"/> from <see cref="ApiDocTags"/>, the per-tag route metadata classes
    /// (for example <see cref="EndpointsApiDoc"/>), and the per-tag schema registrars.
    /// </summary>
    public static class ApiDoc
    {
        /// <summary>
        /// Registers the OpenAPI document (<c>/openapi.json</c>) and Swagger UI (<c>/swagger</c>) on the
        /// webserver, fully configured with the API info, tag groups, bearer security scheme, and the reusable
        /// component schemas. Both routes are unauthenticated.
        /// </summary>
        /// <param name="app">The Watson webserver.</param>
        /// <param name="version">The product version, surfaced as the API document version.</param>
        /// <exception cref="ArgumentNullException">Thrown when <paramref name="app"/> is null.</exception>
        public static void Configure(Webserver app, string version)
        {
            ApiDocConfiguration.Configure(app, version);
        }
    }
}

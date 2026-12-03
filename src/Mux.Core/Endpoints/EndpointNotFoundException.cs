namespace Mux.Core.Endpoints
{
    using System.Collections.Generic;

    /// <summary>
    /// Thrown when an endpoint operation names an endpoint id that is not in <c>endpoints.json</c>. A REST route maps
    /// it to <c>404</c>.
    /// </summary>
    public class EndpointNotFoundException : KeyNotFoundException
    {
        /// <summary>The id that was not found.</summary>
        public string EndpointId { get; }

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="endpointId">The id that was not found.</param>
        public EndpointNotFoundException(string endpointId)
            : base("No endpoint with id '" + endpointId + "' exists in endpoints.json.")
        {
            EndpointId = endpointId ?? string.Empty;
        }
    }
}

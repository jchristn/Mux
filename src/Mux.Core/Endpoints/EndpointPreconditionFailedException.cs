namespace Mux.Core.Endpoints
{
    using System;

    /// <summary>
    /// Thrown when a change carries the revision the caller last saw (an <c>If-Match</c> value) and the endpoint has
    /// changed since. Nothing is written. A REST route maps it to <c>412</c>.
    /// </summary>
    public class EndpointPreconditionFailedException : InvalidOperationException
    {
        /// <summary>The endpoint id.</summary>
        public string EndpointId { get; }

        /// <summary>The revision the caller expected.</summary>
        public string ExpectedRevision { get; }

        /// <summary>The endpoint's revision now.</summary>
        public string ActualRevision { get; }

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="endpointId">The endpoint id.</param>
        /// <param name="expectedRevision">The revision the caller expected.</param>
        /// <param name="actualRevision">The endpoint's revision now.</param>
        public EndpointPreconditionFailedException(string endpointId, string expectedRevision, string actualRevision)
            : base("Endpoint '" + endpointId + "' changed since revision " + expectedRevision + " (now " + actualRevision + "); reload it and try again.")
        {
            EndpointId = endpointId ?? string.Empty;
            ExpectedRevision = expectedRevision ?? string.Empty;
            ActualRevision = actualRevision ?? string.Empty;
        }
    }
}

namespace Mux.Core.Endpoints
{
    using System;

    /// <summary>
    /// Thrown when an endpoint operation would break a uniqueness rule: two endpoints with the same name (compared
    /// case-insensitively) or the same id. A REST route maps it to <c>409</c>.
    /// </summary>
    public class EndpointConflictException : InvalidOperationException
    {
        /// <summary>The conflicting name or id.</summary>
        public string Value { get; }

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="value">The conflicting name or id.</param>
        /// <param name="message">What conflicts, for the user.</param>
        public EndpointConflictException(string value, string message)
            : base(message)
        {
            Value = value ?? string.Empty;
        }
    }
}

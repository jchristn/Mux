namespace Mux.Core.Pricing.Weathertop
{
    using System.Text.Json.Serialization;

    /// <summary>
    /// An <c>application/problem+json</c> error body from Weathertop. A wire type: members mirror the Weathertop OpenAPI contract.
    /// <para>Thread safety: not thread-safe; treat an instance as a value.</para>
    /// </summary>
    public sealed class WeathertopProblem
    {
        #region Public-Members

        /// <summary>A short summary.</summary>
        [JsonPropertyName("title")]
        public string? Title { get; set; }

        /// <summary>The HTTP status.</summary>
        [JsonPropertyName("status")]
        public int Status { get; set; }

        /// <summary>Details, or null.</summary>
        [JsonPropertyName("detail")]
        public string? Detail { get; set; }

        /// <summary>A stable code such as <c>unknown_provider</c>, <c>invalid_request</c>, or <c>not_ready</c>.</summary>
        [JsonPropertyName("code")]
        public string? Code { get; set; }

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Initializes a new instance of the <see cref="WeathertopProblem"/> class.
        /// </summary>
        public WeathertopProblem()
        {
        }

        #endregion
    }
}

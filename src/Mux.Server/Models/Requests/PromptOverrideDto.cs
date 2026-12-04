namespace Mux.Server.Models
{
    /// <summary>
    /// Body of <c>PUT /v3.0/api/prompt-catalog/{key}</c>: the override text for one operational prompt.
    /// </summary>
    public sealed class PromptOverrideDto
    {
        /// <summary>The override text. Required; to restore the default, send <c>DELETE</c>.</summary>
        public string? Content { get; set; } = null;
    }
}

namespace Mux.Core.Settings
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// The <c>keybindings.json</c> document: <c>{ "bindings": { "command.id": "chord" } }</c>.
    /// </summary>
    internal sealed class KeybindingsFile
    {
        /// <summary>
        /// The command-id-to-chord overrides. A null value unbinds the default chord.
        /// </summary>
        [JsonPropertyName("bindings")]
        public Dictionary<string, string?>? Bindings { get; set; }
    }
}

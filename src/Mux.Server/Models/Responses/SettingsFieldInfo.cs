namespace Mux.Server.Models
{
    using System.Collections.Generic;
    using System.Text.Json.Serialization;

    /// <summary>
    /// Metadata and current value of one administrable setting (<c>GET /v3.0/api/settings/fields</c>).
    /// </summary>
    public class SettingsFieldInfo
    {
        /// <summary>The <c>settings.json</c> path, for example <c>rest.port</c>; also the key for <c>PATCH /v3.0/api/settings</c>.</summary>
        [JsonPropertyName("path")]
        public string Path { get; set; } = string.Empty;

        /// <summary>The display section; top-level settings are in <c>general</c>.</summary>
        [JsonPropertyName("section")]
        public string Section { get; set; } = string.Empty;

        /// <summary><c>string</c>, <c>integer</c>, <c>number</c>, <c>boolean</c>, <c>enum</c>, or <c>stringList</c>.</summary>
        [JsonPropertyName("type")]
        public string Type { get; set; } = string.Empty;

        /// <summary><c>live</c> (takes effect at once) or <c>restart</c> (after a restart).</summary>
        [JsonPropertyName("applyMode")]
        public string ApplyMode { get; set; } = string.Empty;

        /// <summary>Whether a saved change needs a restart (<c>applyMode</c> is <c>restart</c>).</summary>
        [JsonPropertyName("restartRequired")]
        public bool RestartRequired { get; set; }

        /// <summary>Whether a change to this field was saved since the server started and waits for a restart.</summary>
        [JsonPropertyName("pendingRestart")]
        public bool PendingRestart { get; set; }

        /// <summary>Whether the value is secret; secrets read as <c>(set)</c> or <c>(not set)</c>.</summary>
        [JsonPropertyName("secret")]
        public bool Secret { get; set; }

        /// <summary>For a secret, whether one is stored; null for other fields.</summary>
        [JsonPropertyName("secretSet")]
        public bool? SecretSet { get; set; }

        /// <summary>The value in effect (environment overrides applied, secrets masked).</summary>
        [JsonPropertyName("value")]
        public object? Value { get; set; }

        /// <summary>The built-in default (secrets masked).</summary>
        [JsonPropertyName("default")]
        public object? Default { get; set; }

        /// <summary>The lowest number allowed, or null.</summary>
        [JsonPropertyName("minimum")]
        public double? Minimum { get; set; }

        /// <summary>The highest number allowed, or null.</summary>
        [JsonPropertyName("maximum")]
        public double? Maximum { get; set; }

        /// <summary>The allowed values of an enum field, or null.</summary>
        [JsonPropertyName("allowedValues")]
        public List<string>? AllowedValues { get; set; }

        /// <summary>The text format: <c>any</c>, <c>notBlank</c>, <c>url</c>, <c>hostname</c>, or <c>key</c>.</summary>
        [JsonPropertyName("format")]
        public string Format { get; set; } = string.Empty;

        /// <summary>The environment variable that overrides the field, or null.</summary>
        [JsonPropertyName("environmentVariable")]
        public string? EnvironmentVariable { get; set; }

        /// <summary>Whether the environment variable is set now; such a field is read only here.</summary>
        [JsonPropertyName("envOverridden")]
        public bool EnvOverridden { get; set; }

        /// <summary>What the setting does, in English.</summary>
        [JsonPropertyName("description")]
        public string Description { get; set; } = string.Empty;
    }
}

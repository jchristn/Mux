namespace Mux.Core.Endpoints
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json;
    using System.Text.Json.Nodes;
    using Mux.Core.Models;

    /// <summary>
    /// Named endpoint fields to change, keyed by their JSON name (for example <c>model</c> or <c>apiKey</c>), each
    /// with its new value as JSON. Only the named fields are written, so two patches to different fields of one
    /// endpoint both survive. A JSON <c>null</c> clears an optional field. The <c>id</c> cannot be patched, and a key
    /// that is not an endpoint field (see <see cref="EndpointFields.KnownKeys"/>) is refused.
    /// <para>Thread safety: not thread safe; build it on one thread, then pass it on.</para>
    /// </summary>
    public sealed class EndpointPatch
    {
        #region Private-Members

        private readonly Dictionary<string, JsonNode?> _Fields = new Dictionary<string, JsonNode?>(StringComparer.Ordinal);

        #endregion

        #region Public-Members

        /// <summary>The field keys in the patch.</summary>
        public IReadOnlyCollection<string> Keys => _Fields.Keys;

        /// <summary>The number of fields in the patch.</summary>
        public int Count => _Fields.Count;

        #endregion

        #region Public-Methods

        /// <summary>
        /// Set a field to a value, serialized the way <c>endpoints.json</c> stores it.
        /// </summary>
        /// <param name="key">The JSON field key, for example <c>model</c>.</param>
        /// <param name="value">The new value; null clears the field.</param>
        /// <returns>This patch, for chaining.</returns>
        /// <exception cref="ArgumentException"><paramref name="key"/> is blank.</exception>
        public EndpointPatch Set(string key, object? value)
        {
            if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("A field key is required.", nameof(key));
            _Fields[key] = value == null ? null : JsonSerializer.SerializeToNode(value, value.GetType());
            return this;
        }

        /// <summary>
        /// Set a field to a JSON value.
        /// </summary>
        /// <param name="key">The JSON field key, for example <c>model</c>.</param>
        /// <param name="value">The new value as JSON; null clears the field.</param>
        /// <returns>This patch, for chaining.</returns>
        /// <exception cref="ArgumentException"><paramref name="key"/> is blank.</exception>
        public EndpointPatch SetJson(string key, JsonNode? value)
        {
            if (string.IsNullOrWhiteSpace(key)) throw new ArgumentException("A field key is required.", nameof(key));
            _Fields[key] = value?.DeepClone();
            return this;
        }

        /// <summary>
        /// The patch that turns <paramref name="before"/> into <paramref name="after"/>: every stored field whose value
        /// differs. A form that edits a copy of an endpoint uses this so only the fields the user changed are written.
        /// The id is never included.
        /// </summary>
        /// <param name="before">The endpoint as the form opened it.</param>
        /// <param name="after">The endpoint as the form saved it.</param>
        /// <returns>The patch; empty when nothing changed.</returns>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public static EndpointPatch FromDifference(EndpointConfig before, EndpointConfig after)
        {
            if (before == null) throw new ArgumentNullException(nameof(before));
            if (after == null) throw new ArgumentNullException(nameof(after));
            JsonObject target = EndpointFields.ToJson(after);
            EndpointPatch patch = new EndpointPatch();
            foreach (string key in EndpointFields.Differences(before, after))
            {
                if (string.Equals(key, "id", StringComparison.Ordinal)) continue;
                patch._Fields[key] = target[key]?.DeepClone();
            }

            return patch;
        }

        /// <summary>
        /// Apply the patch to a copy of an endpoint.
        /// </summary>
        /// <param name="endpoint">The endpoint; not changed.</param>
        /// <returns>The patched copy.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="endpoint"/> is null.</exception>
        /// <exception cref="ArgumentException">The patch names the <c>id</c>, or a value does not fit its field.</exception>
        public EndpointConfig ApplyTo(EndpointConfig endpoint)
        {
            if (endpoint == null) throw new ArgumentNullException(nameof(endpoint));
            JsonObject json = EndpointFields.ToJson(endpoint);
            foreach (KeyValuePair<string, JsonNode?> field in _Fields)
            {
                if (string.Equals(field.Key, "id", StringComparison.OrdinalIgnoreCase))
                {
                    throw new ArgumentException("An endpoint id cannot be changed.", nameof(endpoint));
                }

                if (!EndpointFields.KnownKeys.Contains(field.Key) && !json.ContainsKey(field.Key))
                {
                    throw new ArgumentException("'" + field.Key + "' is not an endpoint field. Fields: " + string.Join(", ", EndpointFields.KnownKeys) + ".", nameof(endpoint));
                }

                json[field.Key] = field.Value?.DeepClone();
            }

            try
            {
                EndpointConfig patched = json.Deserialize<EndpointConfig>() ?? throw new ArgumentException("The patched endpoint is empty.", nameof(endpoint));
                patched.ContextWindowSource = endpoint.ContextWindowSource;
                return patched;
            }
            catch (Exception ex) when (ex is JsonException || ex is ArgumentNullException || ex is InvalidOperationException)
            {
                throw new ArgumentException("The patch for endpoint '" + endpoint.Name + "' has a value that does not fit its field: " + ex.Message, nameof(endpoint), ex);
            }
        }

        #endregion
    }
}

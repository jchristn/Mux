namespace Mux.Core.Endpoints
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Security.Cryptography;
    using System.Text;
    using System.Text.Json;
    using System.Text.Json.Nodes;
    using System.Text.Json.Serialization;
    using Mux.Core.Models;

    /// <summary>
    /// The stored JSON fields of an endpoint: their keys, which differ between two versions, and stable hashes of an
    /// endpoint (its revision) and of a whole list. Works from the serialized form, so a field added to
    /// <see cref="EndpointConfig"/> is covered without changes here.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class EndpointFields
    {
        #region Private-Members

        private static readonly HashSet<string> _KnownKeys = BuildKnownKeys();

        #endregion

        #region Public-Members

        /// <summary>
        /// The JSON keys of every stored <see cref="EndpointConfig"/> field, for example <c>name</c> and <c>apiKey</c>.
        /// </summary>
        public static IReadOnlyCollection<string> KnownKeys => _KnownKeys;

        #endregion

        #region Public-Methods

        /// <summary>
        /// The stored JSON object of an endpoint (what <c>endpoints.json</c> holds for it).
        /// </summary>
        /// <param name="endpoint">The endpoint.</param>
        /// <returns>The JSON object.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="endpoint"/> is null.</exception>
        public static JsonObject ToJson(EndpointConfig endpoint)
        {
            if (endpoint == null) throw new ArgumentNullException(nameof(endpoint));
            return (JsonObject)JsonSerializer.SerializeToNode(endpoint)!;
        }

        /// <summary>
        /// The field keys whose stored value differs between two versions of an endpoint. A missing version counts as
        /// an endpoint with no fields, so an added or removed endpoint yields every field it stores.
        /// </summary>
        /// <param name="before">The earlier version, or null.</param>
        /// <param name="after">The later version, or null.</param>
        /// <returns>The differing keys, sorted ordinally.</returns>
        public static List<string> Differences(EndpointConfig? before, EndpointConfig? after)
        {
            JsonObject left = before == null ? new JsonObject() : ToJson(before);
            JsonObject right = after == null ? new JsonObject() : ToJson(after);
            SortedSet<string> keys = new SortedSet<string>(StringComparer.Ordinal);
            foreach (string key in left.Select(p => p.Key).Union(right.Select(p => p.Key)))
            {
                if (!JsonNode.DeepEquals(left[key], right[key])) keys.Add(key);
            }

            return keys.ToList();
        }

        /// <summary>
        /// The revision of one endpoint: a hash of its stored fields. Any stored change (including whether it is the
        /// default) yields a new revision; the value is what an <c>If-Match</c> precondition compares.
        /// </summary>
        /// <param name="endpoint">The endpoint.</param>
        /// <returns>A lowercase hex SHA-256.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="endpoint"/> is null.</exception>
        public static string Revision(EndpointConfig endpoint)
        {
            return Hash(Canonical(ToJson(endpoint)));
        }

        /// <summary>
        /// The hash of a whole endpoint list, in order.
        /// </summary>
        /// <param name="endpoints">The endpoints.</param>
        /// <returns>A lowercase hex SHA-256.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="endpoints"/> is null.</exception>
        public static string ListHash(IEnumerable<EndpointConfig> endpoints)
        {
            if (endpoints == null) throw new ArgumentNullException(nameof(endpoints));
            JsonArray array = new JsonArray();
            foreach (EndpointConfig endpoint in endpoints)
            {
                if (endpoint != null) array.Add(Canonical(ToJson(endpoint)));
            }

            return Hash(array);
        }

        #endregion

        #region Private-Methods

        private static HashSet<string> BuildKnownKeys()
        {
            HashSet<string> keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (PropertyInfo property in typeof(EndpointConfig).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                JsonPropertyNameAttribute? name = property.GetCustomAttribute<JsonPropertyNameAttribute>();
                if (name != null) keys.Add(name.Name);
            }

            return keys;
        }

        private static JsonNode? Canonical(JsonNode? node)
        {
            if (node is JsonObject obj)
            {
                JsonObject sorted = new JsonObject();
                foreach (KeyValuePair<string, JsonNode?> property in obj.OrderBy(p => p.Key, StringComparer.Ordinal))
                {
                    sorted[property.Key] = Canonical(property.Value);
                }

                return sorted;
            }

            if (node is JsonArray array)
            {
                JsonArray copy = new JsonArray();
                foreach (JsonNode? item in array) copy.Add(Canonical(item));
                return copy;
            }

            return node?.DeepClone();
        }

        private static string Hash(JsonNode? node)
        {
            string json = node == null ? "null" : node.ToJsonString();
            byte[] digest = SHA256.HashData(Encoding.UTF8.GetBytes(json));
            return Convert.ToHexString(digest).ToLowerInvariant();
        }

        #endregion
    }
}

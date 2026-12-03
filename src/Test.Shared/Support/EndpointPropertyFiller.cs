namespace Test.Shared.Support
{
    using System;
    using System.Collections.Generic;
    using System.Reflection;
    using System.Text.Json;
    using Mux.Core.Enums;
    using Mux.Core.Models;

    /// <summary>
    /// Builds an <see cref="EndpointConfig"/> whose every public settable property holds a non-default value, found by
    /// reflection, and compares two endpoints property by property. A property added to <see cref="EndpointConfig"/>
    /// with a type this class does not know fails loudly, so a copy path that misses a new field cannot pass unnoticed.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class EndpointPropertyFiller
    {
        #region Public-Methods

        /// <summary>
        /// The public, readable, and writable instance properties of <see cref="EndpointConfig"/>.
        /// </summary>
        /// <returns>The properties in declaration order.</returns>
        public static List<PropertyInfo> Properties()
        {
            List<PropertyInfo> result = new List<PropertyInfo>();
            foreach (PropertyInfo property in typeof(EndpointConfig).GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (property.CanRead && property.CanWrite && property.GetIndexParameters().Length == 0) result.Add(property);
            }

            return result;
        }

        /// <summary>
        /// An endpoint with a non-default value in every property.
        /// </summary>
        /// <returns>The filled endpoint.</returns>
        /// <exception cref="InvalidOperationException">A property has a type with no known non-default value.</exception>
        public static EndpointConfig Filled()
        {
            EndpointConfig endpoint = new EndpointConfig();
            PropertyInfo? source = null;
            foreach (PropertyInfo property in Properties())
            {
                if (property.Name == nameof(EndpointConfig.ContextWindowSource))
                {
                    source = property;
                    continue;
                }

                property.SetValue(endpoint, ValueFor(property));
            }

            // Set last: assigning ContextWindow marks the source "endpoint".
            if (source != null) source.SetValue(endpoint, EndpointConfig.ContextWindowSourceCli);
            return endpoint;
        }

        /// <summary>
        /// The names of the properties whose values differ between two endpoints, compared as JSON.
        /// </summary>
        /// <param name="expected">The original.</param>
        /// <param name="actual">The copy.</param>
        /// <param name="includeNotPersisted">True to compare properties marked <c>[JsonIgnore]</c> as well.</param>
        /// <returns>The differing property names; empty when every compared property matches.</returns>
        public static List<string> Differences(EndpointConfig expected, EndpointConfig actual, bool includeNotPersisted)
        {
            List<string> result = new List<string>();
            foreach (PropertyInfo property in Properties())
            {
                if (!includeNotPersisted && IsNotPersisted(property)) continue;
                string left = JsonSerializer.Serialize(property.GetValue(expected));
                string right = JsonSerializer.Serialize(property.GetValue(actual));
                if (!string.Equals(left, right, StringComparison.Ordinal)) result.Add(property.Name + " (expected " + left + ", got " + right + ")");
            }

            return result;
        }

        #endregion

        #region Private-Methods

        private static bool IsNotPersisted(PropertyInfo property)
        {
            System.Text.Json.Serialization.JsonIgnoreAttribute? ignore = property.GetCustomAttribute<System.Text.Json.Serialization.JsonIgnoreAttribute>();
            return ignore != null && ignore.Condition == System.Text.Json.Serialization.JsonIgnoreCondition.Always;
        }

        private static object? ValueFor(PropertyInfo property)
        {
            Type type = property.PropertyType;
            if (type == typeof(string)) return "v-" + property.Name;
            if (type == typeof(bool)) return true;
            if (type == typeof(int)) return ((int)property.GetValue(new EndpointConfig())!) + 1;
            if (type == typeof(int?)) return 7;
            if (type == typeof(double)) return 0.7;
            if (type == typeof(AdapterTypeEnum)) return AdapterTypeEnum.OpenAiCompatible;
            if (type == typeof(AuthPlacementEnum)) return AuthPlacementEnum.Query;
            if (type == typeof(Dictionary<string, string>)) return new Dictionary<string, string> { ["X-Filled"] = "header-value" };
            if (type == typeof(Dictionary<string, JsonElement>))
            {
                using JsonDocument document = JsonDocument.Parse("{\"futureField\":{\"nested\":[1,2]}}");
                return new Dictionary<string, JsonElement> { ["futureField"] = document.RootElement.GetProperty("futureField").Clone() };
            }

            if (type == typeof(BackendQuirks))
            {
                return new BackendQuirks
                {
                    AssembleToolCallDeltas = true,
                    SupportsParallelToolCalls = true,
                    SupportsTools = false,
                    EnableMalformedToolCallRecovery = true,
                    RequiresToolResultContentAsString = true,
                    DefaultFinishReason = "length",
                    StripRequestFields = new List<string> { "seed" }
                };
            }

            if (type == typeof(ReasoningEffortConfig))
            {
                return new ReasoningEffortConfig { Level = ReasoningLevelEnum.High, OpenAiValue = "high", GeminiThinkingBudget = 2048, OllamaThink = "high" };
            }

            throw new InvalidOperationException("EndpointPropertyFiller has no non-default value for EndpointConfig." + property.Name + " (" + type.Name + "). Add one so copy paths are checked for it.");
        }

        #endregion
    }
}

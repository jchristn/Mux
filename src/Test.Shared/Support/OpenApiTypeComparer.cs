namespace Test.Shared.Support
{
    using System;
    using System.Collections;
    using System.Collections.Generic;
    using System.Linq;
    using System.Reflection;
    using System.Text.Json;
    using System.Text.Json.Serialization;

    /// <summary>
    /// Compares the component schemas of a served OpenAPI document with the .NET types the server serializes (a
    /// component is named after its type): every serialized property is documented and every documented property
    /// exists, a nullable property (a nullable reference or <see cref="Nullable{T}"/>) is marked <c>nullable</c> and a
    /// non-nullable one is not, a string-keyed dictionary is a map with <c>additionalProperties</c>, and a collection
    /// is an array. Inline object schemas are compared with their property's type the same way.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class OpenApiTypeComparer
    {
        #region Public-Methods

        /// <summary>
        /// Compare every component schema of <paramref name="document"/> with its type.
        /// </summary>
        /// <param name="document">The document root.</param>
        /// <param name="assemblies">The assemblies holding the serialized types.</param>
        /// <returns>The differences found; empty when the document matches the types.</returns>
        /// <exception cref="ArgumentNullException">assemblies is null.</exception>
        public static List<string> Compare(JsonElement document, IEnumerable<Assembly> assemblies)
        {
            if (assemblies == null) throw new ArgumentNullException(nameof(assemblies));
            List<Type> types = assemblies.SelectMany(a => a.GetExportedTypes()).Where(t => !t.IsGenericTypeDefinition).ToList();
            List<string> errors = new List<string>();
            JsonElement schemas = document.GetProperty("components").GetProperty("schemas");
            foreach (JsonProperty component in schemas.EnumerateObject())
            {
                List<Type> matches = types.Where(t => t.Name == component.Name).ToList();
                if (matches.Count != 1)
                {
                    errors.Add(component.Name + ": " + matches.Count + " types carry this name; a component is named after exactly one serialized type");
                    continue;
                }

                CompareObject(component.Name, component.Value, matches[0], errors);
            }

            return errors;
        }

        #endregion

        #region Private-Methods

        private static void CompareObject(string at, JsonElement schema, Type type, List<string> errors)
        {
            if (!schema.TryGetProperty("properties", out JsonElement properties))
            {
                errors.Add(at + ": the schema lists no properties for " + type.Name);
                return;
            }

            Dictionary<string, PropertyInfo> serialized = Serialized(type);
            foreach (JsonProperty documented in properties.EnumerateObject())
            {
                if (!serialized.ContainsKey(documented.Name)) errors.Add(at + "." + documented.Name + " is documented but " + type.Name + " has no such property");
            }

            NullabilityInfoContext nullability = new NullabilityInfoContext();
            foreach (KeyValuePair<string, PropertyInfo> pair in serialized)
            {
                string where = at + "." + pair.Key;
                if (!properties.TryGetProperty(pair.Key, out JsonElement property))
                {
                    errors.Add(where + " is serialized but not documented");
                    continue;
                }

                CompareProperty(where, property, pair.Value, nullability, errors);
            }
        }

        private static void CompareProperty(string where, JsonElement property, PropertyInfo info, NullabilityInfoContext nullability, List<string> errors)
        {
            if (property.TryGetProperty("$ref", out JsonElement _)) return;
            Type type = info.PropertyType;
            bool nullable = Nullable.GetUnderlyingType(type) != null || (!type.IsValueType && nullability.Create(info).ReadState == NullabilityState.Nullable);
            bool documentedNullable = property.TryGetProperty("nullable", out JsonElement flag) && flag.ValueKind == JsonValueKind.True;
            if (nullable && !documentedNullable) errors.Add(where + " is nullable (" + Describe(type) + ") but its schema is not");
            if (!nullable && documentedNullable) errors.Add(where + " is not nullable (" + Describe(type) + ") but its schema is");

            Type underlying = Nullable.GetUnderlyingType(type) ?? type;
            string documentedType = property.TryGetProperty("type", out JsonElement t) ? t.GetString() ?? String.Empty : String.Empty;
            bool map = DictionaryValue(underlying) != null;
            bool documentedMap = property.TryGetProperty("additionalProperties", out JsonElement _);
            if (map && !documentedMap) errors.Add(where + " is a string-keyed map (" + Describe(type) + ") but its schema has no additionalProperties");
            if (!map && documentedMap && underlying != typeof(JsonElement) && underlying != typeof(object)) errors.Add(where + " documents additionalProperties but " + Describe(type) + " is not a map");
            bool array = !map && underlying != typeof(string) && typeof(IEnumerable).IsAssignableFrom(underlying);
            if (array && documentedType != "array") errors.Add(where + " is a collection (" + Describe(type) + ") but its schema type is '" + documentedType + "'");
            if (!array && documentedType == "array") errors.Add(where + " is documented as an array but is " + Describe(type));

            if (!map && !array && documentedType == "object" && property.TryGetProperty("properties", out JsonElement _) && underlying.IsClass && underlying != typeof(string))
            {
                CompareObject(where, property, underlying, errors);
            }
        }

        private static Dictionary<string, PropertyInfo> Serialized(Type type)
        {
            Dictionary<string, PropertyInfo> result = new Dictionary<string, PropertyInfo>(StringComparer.Ordinal);
            foreach (PropertyInfo property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!property.CanRead || property.GetIndexParameters().Length > 0 || property.GetMethod == null || !property.GetMethod.IsPublic) continue;
                JsonIgnoreAttribute? ignore = property.GetCustomAttribute<JsonIgnoreAttribute>();
                if (ignore != null && ignore.Condition == JsonIgnoreCondition.Always) continue;
                JsonPropertyNameAttribute? named = property.GetCustomAttribute<JsonPropertyNameAttribute>();
                string name = named != null ? named.Name : JsonNamingPolicy.CamelCase.ConvertName(property.Name);
                result[name] = property;
            }

            return result;
        }

        private static Type? DictionaryValue(Type type)
        {
            foreach (Type candidate in new[] { type }.Concat(type.GetInterfaces()))
            {
                if (!candidate.IsGenericType) continue;
                Type definition = candidate.GetGenericTypeDefinition();
                if ((definition == typeof(IDictionary<,>) || definition == typeof(IReadOnlyDictionary<,>)) && candidate.GetGenericArguments()[0] == typeof(string))
                {
                    return candidate.GetGenericArguments()[1];
                }
            }

            return null;
        }

        private static string Describe(Type type)
        {
            if (!type.IsGenericType) return type.Name;
            return type.Name.Substring(0, type.Name.IndexOf('`')) + "<" + String.Join(", ", type.GetGenericArguments().Select(Describe)) + ">";
        }

        #endregion
    }
}

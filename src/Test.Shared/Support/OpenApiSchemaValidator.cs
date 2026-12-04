namespace Test.Shared.Support
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json;

    /// <summary>
    /// Validates JSON values against the schemas of a served OpenAPI 3.0 document, strictly enough to prove the
    /// document describes what the server sends. Beyond types, enums, and <c>required</c>, an object may hold only the
    /// properties its schema lists (or any key when it declares <c>additionalProperties</c>), a property the schema
    /// lists without <c>nullable</c> must be present and not null (the server omits null properties, so an absent
    /// property means a null value), and only a <c>$ref</c> property may be absent (OpenAPI 3.0 cannot mark a
    /// <c>$ref</c> nullable).
    /// <para>Thread safety: stateless after construction; safe to call concurrently.</para>
    /// </summary>
    public sealed class OpenApiSchemaValidator
    {
        #region Private-Members

        private readonly JsonElement _Schemas;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate over a parsed document.
        /// </summary>
        /// <param name="document">The document root; it must outlive the validator.</param>
        /// <exception cref="ArgumentException">The document has no <c>components.schemas</c>.</exception>
        public OpenApiSchemaValidator(JsonElement document)
        {
            if (!document.TryGetProperty("components", out JsonElement components) || !components.TryGetProperty("schemas", out _Schemas))
            {
                throw new ArgumentException("The OpenAPI document has no components.schemas.", nameof(document));
            }
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Validate a value.
        /// </summary>
        /// <param name="value">The value.</param>
        /// <param name="schema">The schema, possibly a <c>$ref</c>.</param>
        /// <param name="path">The value's location for messages, for example <c>$</c>.</param>
        /// <returns>The problems found; empty when the value matches.</returns>
        public List<string> Validate(JsonElement value, JsonElement schema, string path)
        {
            List<string> errors = new List<string>();
            Check(value, schema, path, errors, 0);
            return errors;
        }

        /// <summary>
        /// Resolve a schema that may be a <c>$ref</c> into the component it names.
        /// </summary>
        /// <param name="schema">The schema.</param>
        /// <returns>The resolved schema.</returns>
        /// <exception cref="KeyNotFoundException">The reference names no component.</exception>
        public JsonElement Resolve(JsonElement schema)
        {
            if (schema.ValueKind == JsonValueKind.Object && schema.TryGetProperty("$ref", out JsonElement reference))
            {
                string name = reference.GetString() ?? String.Empty;
                name = name.Substring(name.LastIndexOf('/') + 1);
                if (!_Schemas.TryGetProperty(name, out JsonElement resolved)) throw new KeyNotFoundException("No component schema named " + name + ".");
                return Resolve(resolved);
            }

            return schema;
        }

        #endregion

        #region Private-Methods

        private void Check(JsonElement value, JsonElement schema, string path, List<string> errors, int depth)
        {
            if (depth > 64) return;
            schema = Resolve(schema);
            if (schema.ValueKind != JsonValueKind.Object) return;

            if (value.ValueKind == JsonValueKind.Null)
            {
                if (!Flag(schema, "nullable") && schema.EnumerateObject().MoveNext()) errors.Add(path + " is null but its schema is not nullable");
                return;
            }

            if (schema.TryGetProperty("oneOf", out JsonElement oneOf))
            {
                foreach (JsonElement branch in oneOf.EnumerateArray())
                {
                    List<string> branchErrors = new List<string>();
                    Check(value, branch, path, branchErrors, depth + 1);
                    if (branchErrors.Count == 0) return;
                }

                errors.Add(path + " matches no oneOf branch");
                return;
            }

            string type = schema.TryGetProperty("type", out JsonElement typeElement) ? typeElement.GetString() ?? String.Empty : String.Empty;
            switch (type)
            {
                case "object":
                    CheckObject(value, schema, path, errors, depth);
                    break;
                case "array":
                    if (value.ValueKind != JsonValueKind.Array) { errors.Add(path + " should be an array but is " + value.ValueKind); break; }
                    if (schema.TryGetProperty("items", out JsonElement items))
                    {
                        int index = 0;
                        foreach (JsonElement item in value.EnumerateArray()) Check(item, items, path + "[" + index++ + "]", errors, depth + 1);
                    }

                    break;
                case "string":
                    if (value.ValueKind != JsonValueKind.String) { errors.Add(path + " should be a string but is " + value.ValueKind); break; }
                    if (schema.TryGetProperty("enum", out JsonElement values))
                    {
                        bool found = false;
                        foreach (JsonElement allowed in values.EnumerateArray()) found |= allowed.ValueKind == JsonValueKind.String && allowed.GetString() == value.GetString();
                        if (!found) errors.Add(path + " value '" + value.GetString() + "' is not in its enum");
                    }

                    break;
                case "integer":
                    if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out long _)) errors.Add(path + " should be an integer but is " + value.GetRawText());
                    break;
                case "number":
                    if (value.ValueKind != JsonValueKind.Number) errors.Add(path + " should be a number but is " + value.ValueKind);
                    break;
                case "boolean":
                    if (value.ValueKind != JsonValueKind.True && value.ValueKind != JsonValueKind.False) errors.Add(path + " should be a boolean but is " + value.ValueKind);
                    break;
            }
        }

        private void CheckObject(JsonElement value, JsonElement schema, string path, List<string> errors, int depth)
        {
            if (value.ValueKind != JsonValueKind.Object)
            {
                errors.Add(path + " should be an object but is " + value.ValueKind);
                return;
            }

            bool hasProperties = schema.TryGetProperty("properties", out JsonElement properties);
            bool hasAdditional = schema.TryGetProperty("additionalProperties", out JsonElement additional);
            foreach (JsonProperty property in value.EnumerateObject())
            {
                string at = path + "." + property.Name;
                if (hasProperties && properties.TryGetProperty(property.Name, out JsonElement propertySchema))
                {
                    Check(property.Value, propertySchema, at, errors, depth + 1);
                }
                else if (hasAdditional)
                {
                    if (additional.ValueKind == JsonValueKind.Object) Check(property.Value, additional, at, errors, depth + 1);
                }
                else
                {
                    errors.Add(at + " is not in its schema");
                }
            }

            if (hasProperties)
            {
                foreach (JsonProperty declared in properties.EnumerateObject())
                {
                    if (value.TryGetProperty(declared.Name, out JsonElement _)) continue;
                    if (declared.Value.TryGetProperty("$ref", out JsonElement _)) continue;
                    if (Flag(declared.Value, "nullable")) continue;
                    errors.Add(path + "." + declared.Name + " is absent (null) but its schema is not nullable");
                }
            }

            if (schema.TryGetProperty("required", out JsonElement required))
            {
                foreach (JsonElement name in required.EnumerateArray())
                {
                    if (!value.TryGetProperty(name.GetString() ?? String.Empty, out JsonElement _)) errors.Add(path + "." + name.GetString() + " is required");
                }
            }
        }

        private static bool Flag(JsonElement schema, string name)
        {
            return schema.TryGetProperty(name, out JsonElement flag) && flag.ValueKind == JsonValueKind.True;
        }

        #endregion
    }
}

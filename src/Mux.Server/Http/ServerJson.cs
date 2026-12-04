namespace Mux.Server.Http
{
    using System;
    using System.Globalization;
    using System.Text.Json;
    using System.Text.Json.Serialization;
    using Mux.Server.Exceptions;

    /// <summary>
    /// The REST serializer: camelCase property names, nulls omitted, enums as camelCase strings, and every
    /// <see cref="DateTime"/> written as ISO 8601 UTC. Request bodies are read case-insensitively, so PascalCase input
    /// still binds. Dictionary keys are left as they are.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class ServerJson
    {
        #region Public-Members

        /// <summary>
        /// The shared options.
        /// </summary>
        public static readonly JsonSerializerOptions Options = CreateOptions();

        #endregion

        #region Public-Methods

        /// <summary>
        /// Serialize a value.
        /// </summary>
        /// <param name="value">Value; null serializes as <c>null</c>.</param>
        /// <returns>JSON text.</returns>
        public static string Serialize(object? value)
        {
            return JsonSerializer.Serialize(value, value?.GetType() ?? typeof(object), Options);
        }

        /// <summary>
        /// Deserialize a request body. A blank body yields a new instance.
        /// </summary>
        /// <typeparam name="T">Body type.</typeparam>
        /// <param name="body">JSON text, or null.</param>
        /// <returns>The value; never null.</returns>
        /// <exception cref="InvalidInputException">The body is not valid JSON for the type.</exception>
        public static T Deserialize<T>(string? body) where T : class, new()
        {
            if (String.IsNullOrWhiteSpace(body)) return new T();
            try
            {
                return JsonSerializer.Deserialize<T>(body, Options) ?? new T();
            }
            catch (JsonException e)
            {
                throw new InvalidInputException("The request body is not valid JSON: " + e.Message) { DetailCode = "InvalidJson" };
            }
            catch (NotSupportedException e)
            {
                throw new InvalidInputException("The request body is not valid JSON: " + e.Message) { DetailCode = "InvalidJson" };
            }
        }

        #endregion

        #region Private-Methods

        private static JsonSerializerOptions CreateOptions()
        {
            JsonSerializerOptions options = new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                PropertyNameCaseInsensitive = true,
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
                NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals
            };
            options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
            options.Converters.Add(new UtcDateTimeConverter());
            return options;
        }

        #endregion
    }
}

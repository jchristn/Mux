namespace Mux.Server.Http
{
    using System;
    using System.Globalization;
    using System.Text.Json;
    using System.Text.Json.Serialization;

    /// <summary>
    /// Writes every <see cref="DateTime"/> as ISO 8601 UTC with a <c>Z</c> suffix, converting local times first and
    /// treating unspecified ones as UTC, and reads ISO 8601 values as UTC.
    /// </summary>
    public sealed class UtcDateTimeConverter : JsonConverter<DateTime>
    {
        #region Public-Methods

        /// <inheritdoc />
        public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            string? text = reader.GetString();
            if (String.IsNullOrWhiteSpace(text)) return DateTime.MinValue;
            if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out DateTime parsed))
            {
                throw new JsonException("'" + text + "' is not an ISO 8601 timestamp.");
            }

            return DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
        }

        /// <inheritdoc />
        public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
        {
            DateTime utc = value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : DateTime.SpecifyKind(value, DateTimeKind.Utc);
            writer.WriteStringValue(utc.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture));
        }

        #endregion
    }
}

namespace Mux.Server.Administration
{
    using System;
    using System.Collections.Generic;
    using System.Globalization;
    using System.Linq;
    using System.Text.Json;
    using Mux.Core.Models;

    /// <summary>
    /// One administrable setting: its <c>settings.json</c> path, type, range or allowed values, format, secrecy,
    /// overriding environment variable, description, and whether a change applies live or after a restart, plus typed
    /// read, write, parse, and check.
    /// <para>Thread safety: immutable; safe to use concurrently. Reading and writing a <see cref="MuxSettings"/> is as
    /// thread safe as that object.</para>
    /// </summary>
    public sealed class SettingsField
    {
        #region Public-Members

        /// <summary>The mask shown for a secret that is set.</summary>
        public const string SecretSetMask = "(set)";

        /// <summary>The mask shown for a secret that is not set.</summary>
        public const string SecretNotSetMask = "(not set)";

        /// <summary>The path in <c>settings.json</c>, for example <c>rest.requestHistory.retentionDays</c>.</summary>
        public string Path { get; }

        /// <summary>The display section, for example <c>rest</c>; top-level settings are in <c>general</c>.</summary>
        public string Section { get; }

        /// <summary>The value type.</summary>
        public SettingsFieldTypeEnum Type { get; }

        /// <summary>When a saved change takes effect.</summary>
        public SettingsApplyModeEnum ApplyMode { get; }

        /// <summary>Whether the value is secret: it is masked on read and never logged or audited.</summary>
        public bool Secret { get; }

        /// <summary>The lowest number allowed, or null.</summary>
        public double? Minimum { get; }

        /// <summary>The highest number allowed, or null.</summary>
        public double? Maximum { get; }

        /// <summary>The allowed values of an <see cref="SettingsFieldTypeEnum.Enum"/> field; empty otherwise.</summary>
        public IReadOnlyList<string> AllowedValues { get; }

        /// <summary>The format of a text field or of each list entry.</summary>
        public SettingsTextFormatEnum Format { get; }

        /// <summary>The environment variable that overrides the field, or null.</summary>
        public string? EnvironmentVariable { get; }

        /// <summary>What the setting does, in English.</summary>
        public string Description { get; }

        #endregion

        #region Private-Members

        private static readonly JsonSerializerOptions _CompareOptions = new JsonSerializerOptions();
        private readonly Func<MuxSettings, object?> _Getter;
        private readonly Action<MuxSettings, object?> _Setter;

        #endregion

        #region Constructors-and-Factories

        /// <summary>
        /// Instantiate.
        /// </summary>
        /// <param name="path">The <c>settings.json</c> path.</param>
        /// <param name="type">The value type.</param>
        /// <param name="applyMode">When a change takes effect.</param>
        /// <param name="getter">Reads the value (string, long, double, bool, or a list of strings).</param>
        /// <param name="setter">Writes a parsed value.</param>
        /// <param name="description">What the setting does.</param>
        /// <param name="secret">Whether the value is secret.</param>
        /// <param name="minimum">The lowest number, or null.</param>
        /// <param name="maximum">The highest number, or null.</param>
        /// <param name="allowedValues">The allowed values of an enum field, or null.</param>
        /// <param name="format">The text format.</param>
        /// <param name="environmentVariable">The overriding environment variable, or null.</param>
        /// <exception cref="ArgumentException">path is blank.</exception>
        /// <exception cref="ArgumentNullException">getter or setter is null.</exception>
        public SettingsField(
            string path,
            SettingsFieldTypeEnum type,
            SettingsApplyModeEnum applyMode,
            Func<MuxSettings, object?> getter,
            Action<MuxSettings, object?> setter,
            string description,
            bool secret = false,
            double? minimum = null,
            double? maximum = null,
            IReadOnlyList<string>? allowedValues = null,
            SettingsTextFormatEnum format = SettingsTextFormatEnum.Any,
            string? environmentVariable = null)
        {
            if (String.IsNullOrWhiteSpace(path)) throw new ArgumentException("A settings path is required.", nameof(path));
            Path = path;
            int dot = path.IndexOf('.', StringComparison.Ordinal);
            Section = dot < 0 ? "general" : path.Substring(0, dot);
            Type = type;
            ApplyMode = applyMode;
            _Getter = getter ?? throw new ArgumentNullException(nameof(getter));
            _Setter = setter ?? throw new ArgumentNullException(nameof(setter));
            Description = description ?? String.Empty;
            Secret = secret;
            Minimum = minimum;
            Maximum = maximum;
            AllowedValues = allowedValues ?? new List<string>();
            Format = format;
            EnvironmentVariable = environmentVariable;
        }

        #endregion

        #region Public-Methods

        /// <summary>
        /// Read the value from settings.
        /// </summary>
        /// <param name="settings">The settings.</param>
        /// <returns>The value.</returns>
        /// <exception cref="ArgumentNullException">settings is null.</exception>
        public object? Read(MuxSettings settings)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            return _Getter(settings);
        }

        /// <summary>
        /// Write a parsed value to settings (the model's own setters clamp and normalize).
        /// </summary>
        /// <param name="settings">The settings.</param>
        /// <param name="value">The value from <see cref="Parse"/>.</param>
        /// <exception cref="ArgumentNullException">settings is null.</exception>
        public void Write(MuxSettings settings, object? value)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            _Setter(settings, value);
        }

        /// <summary>
        /// The value to show: the value itself, or <see cref="SecretSetMask"/> or <see cref="SecretNotSetMask"/> for a
        /// secret.
        /// </summary>
        /// <param name="settings">The settings.</param>
        /// <returns>The display value.</returns>
        public object? Display(MuxSettings settings)
        {
            object? value = Read(settings);
            if (!Secret) return value;
            return value is string text && text.Length > 0 ? SecretSetMask : SecretNotSetMask;
        }

        /// <summary>
        /// Whether the field's environment variable is set to a value that overrides the file.
        /// </summary>
        /// <returns>True when overridden.</returns>
        public bool IsEnvironmentOverridden()
        {
            if (String.IsNullOrEmpty(EnvironmentVariable)) return false;
            string? value = Environment.GetEnvironmentVariable(EnvironmentVariable);
            if (String.IsNullOrWhiteSpace(value)) return false;
            switch (Type)
            {
                case SettingsFieldTypeEnum.Boolean:
                    string flag = value.Trim().ToLowerInvariant();
                    return flag == "1" || flag == "0" || flag == "true" || flag == "false" || flag == "yes" || flag == "no" || flag == "y" || flag == "n" || flag == "on" || flag == "off";
                case SettingsFieldTypeEnum.Integer:
                    return Int64.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long _);
                default:
                    return true;
            }
        }

        /// <summary>
        /// Whether two values are equal as JSON.
        /// </summary>
        /// <param name="a">One value.</param>
        /// <param name="b">The other value.</param>
        /// <returns>True when equal.</returns>
        public static bool ValuesEqual(object? a, object? b)
        {
            return JsonSerializer.Serialize(Normalize(a), _CompareOptions) == JsonSerializer.Serialize(Normalize(b), _CompareOptions);
        }

        /// <summary>
        /// Whether a JSON value is one of the secret masks (sent back unchanged by clients that round-trip a read).
        /// </summary>
        /// <param name="element">The value.</param>
        /// <returns>True for a mask.</returns>
        public static bool IsMask(JsonElement element)
        {
            if (element.ValueKind != JsonValueKind.String) return false;
            string? text = element.GetString();
            return text == SecretSetMask || text == SecretNotSetMask;
        }

        /// <summary>
        /// Parse and check a JSON value for this field.
        /// </summary>
        /// <param name="element">The value.</param>
        /// <param name="value">The parsed value when valid.</param>
        /// <returns>The error, or null when valid.</returns>
        public SettingsFieldError? Parse(JsonElement element, out object? value)
        {
            value = null;
            switch (Type)
            {
                case SettingsFieldTypeEnum.Integer:
                    if (element.ValueKind != JsonValueKind.Number || !element.TryGetInt64(out long number)) return Error("InvalidType", "must be a whole number");
                    value = number;
                    return Check(value);
                case SettingsFieldTypeEnum.Number:
                    if (element.ValueKind != JsonValueKind.Number || !element.TryGetDouble(out double real) || !Double.IsFinite(real)) return Error("InvalidType", "must be a number");
                    value = real;
                    return Check(value);
                case SettingsFieldTypeEnum.Boolean:
                    if (element.ValueKind != JsonValueKind.True && element.ValueKind != JsonValueKind.False) return Error("InvalidType", "must be true or false");
                    value = element.GetBoolean();
                    return null;
                case SettingsFieldTypeEnum.Enum:
                    string? name = element.ValueKind == JsonValueKind.String ? element.GetString() : null;
                    string? match = name == null ? null : AllowedValues.FirstOrDefault(v => String.Equals(v, name.Trim(), StringComparison.OrdinalIgnoreCase));
                    if (match == null) return Error("InvalidValue", "must be one of " + String.Join(", ", AllowedValues));
                    value = match;
                    return null;
                case SettingsFieldTypeEnum.StringList:
                    if (element.ValueKind != JsonValueKind.Array) return Error("InvalidType", "must be an array of strings");
                    List<string> items = new List<string>();
                    foreach (JsonElement item in element.EnumerateArray())
                    {
                        if (item.ValueKind != JsonValueKind.String) return Error("InvalidType", "must be an array of strings");
                        items.Add((item.GetString() ?? String.Empty).Trim());
                    }

                    value = items;
                    return Check(value);
                default:
                    if (element.ValueKind == JsonValueKind.Null && Format == SettingsTextFormatEnum.Any)
                    {
                        value = String.Empty;
                        return null;
                    }

                    if (element.ValueKind != JsonValueKind.String) return Error("InvalidType", "must be a string");
                    value = element.GetString() ?? String.Empty;
                    return Check(value);
            }
        }

        /// <summary>
        /// Check a parsed value against the range and format.
        /// </summary>
        /// <param name="value">The value.</param>
        /// <returns>The error, or null when valid.</returns>
        public SettingsFieldError? Check(object? value)
        {
            double? number = value is long whole ? whole : value is double real ? real : (double?)null;
            if (number.HasValue)
            {
                if ((Minimum.HasValue && number.Value < Minimum.Value) || (Maximum.HasValue && number.Value > Maximum.Value))
                {
                    return Error("OutOfRange", "must be between " + Minimum?.ToString(CultureInfo.InvariantCulture) + " and " + Maximum?.ToString(CultureInfo.InvariantCulture));
                }

                return null;
            }

            if (value is string text)
            {
                if (Format != SettingsTextFormatEnum.Any && String.IsNullOrWhiteSpace(text)) return Error("Required", "must not be empty");
                string? problem = FormatProblem(text);
                return problem == null ? null : Error("InvalidValue", problem);
            }

            if (value is List<string> list)
            {
                foreach (string item in list)
                {
                    string? problem = String.IsNullOrWhiteSpace(item) ? "must not contain empty entries" : FormatProblem(item);
                    if (problem != null) return Error("InvalidValue", problem + " ('" + item + "')");
                }
            }

            return null;
        }

        #endregion

        #region Private-Methods

        private static object? Normalize(object? value)
        {
            if (value is int i) return (long)i;
            if (value is float f) return (double)f;
            return value;
        }

        private SettingsFieldError Error(string code, string problem)
        {
            return new SettingsFieldError(Path, code, Path + " " + problem + ".");
        }

        private string? FormatProblem(string text)
        {
            switch (Format)
            {
                case SettingsTextFormatEnum.Url:
                    bool url = Uri.TryCreate(text.Trim(), UriKind.Absolute, out Uri? uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
                    return url ? null : "must be an absolute http or https URL";
                case SettingsTextFormatEnum.Hostname:
                    return text.Trim().Any(c => Char.IsWhiteSpace(c) || c == '/') ? "must be a host name or IP address" : null;
                case SettingsTextFormatEnum.Key:
                    return text.Trim().Length < 16 ? "must be at least 16 characters" : null;
                default:
                    return null;
            }
        }

        #endregion
    }
}

namespace Mux.Server.Administration
{
    using System;
    using System.Collections.Generic;
    using System.Text.Json;
    using Mux.Core.Models;

    /// <summary>
    /// Validates a partial <c>settings.json</c>-shaped body against <see cref="SettingsCatalog"/> and applies the result.
    /// Every field is checked before anything is applied; a secret sent as a mask or null is left unchanged; a field an
    /// environment variable overrides may only be sent with its effective value; a value equal to the saved one is not a
    /// change.
    /// <para>Thread safety: stateless; safe to call concurrently.</para>
    /// </summary>
    public static class SettingsUpdater
    {
        #region Public-Methods

        /// <summary>
        /// Validate a body.
        /// </summary>
        /// <param name="body">The body (a JSON object).</param>
        /// <param name="saved">The settings as persisted (without environment overrides).</param>
        /// <param name="effective">The settings in effect (with environment overrides).</param>
        /// <returns>The changes and errors.</returns>
        /// <exception cref="ArgumentNullException">saved or effective is null.</exception>
        public static SettingsUpdate Prepare(JsonElement body, MuxSettings saved, MuxSettings effective)
        {
            if (saved == null) throw new ArgumentNullException(nameof(saved));
            if (effective == null) throw new ArgumentNullException(nameof(effective));
            SettingsUpdate update = new SettingsUpdate();
            if (body.ValueKind != JsonValueKind.Object)
            {
                update.Errors.Add(new SettingsFieldError(String.Empty, "InvalidType", "The body must be a settings object."));
                return update;
            }

            Walk(body, String.Empty, saved, effective, update);
            return update;
        }

        /// <summary>
        /// Apply validated changes to settings.
        /// </summary>
        /// <param name="settings">The settings to change.</param>
        /// <param name="update">The validated update.</param>
        /// <exception cref="ArgumentNullException">An argument is null.</exception>
        public static void Apply(MuxSettings settings, SettingsUpdate update)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (update == null) throw new ArgumentNullException(nameof(update));
            foreach (SettingsChange change in update.Changes) change.Field.Write(settings, change.Value);
        }

        #endregion

        #region Private-Methods

        private static void Walk(JsonElement element, string prefix, MuxSettings saved, MuxSettings effective, SettingsUpdate update)
        {
            foreach (JsonProperty property in element.EnumerateObject())
            {
                string path = prefix.Length == 0 ? property.Name : prefix + "." + property.Name;
                SettingsField? field = SettingsCatalog.Find(path);
                if (field != null)
                {
                    Consider(field, property.Value, saved, effective, update);
                }
                else if (SettingsCatalog.IsGroup(path))
                {
                    if (property.Value.ValueKind == JsonValueKind.Object) Walk(property.Value, path, saved, effective, update);
                    else if (property.Value.ValueKind != JsonValueKind.Null) update.Errors.Add(new SettingsFieldError(path, "InvalidType", path + " must be an object."));
                }
                else if (SettingsCatalog.IsReadOnly(path))
                {
                    update.Errors.Add(new SettingsFieldError(path, "ReadOnly", path + " changes only by signing this machine in to or out of Mux Cloud."));
                }
                else
                {
                    update.Errors.Add(new SettingsFieldError(path, "UnknownSetting", path + " is not an administrable setting."));
                }
            }
        }

        private static void Consider(SettingsField field, JsonElement value, MuxSettings saved, MuxSettings effective, SettingsUpdate update)
        {
            if (field.Secret && (SettingsField.IsMask(value) || value.ValueKind == JsonValueKind.Null)) return;
            SettingsFieldError? error = field.Parse(value, out object? parsed);
            if (error != null)
            {
                update.Errors.Add(error);
                return;
            }

            if (field.IsEnvironmentOverridden())
            {
                if (!SettingsField.ValuesEqual(parsed, field.Read(effective)))
                {
                    update.Errors.Add(new SettingsFieldError(field.Path, "EnvironmentOverridden", field.Path + " is set by " + field.EnvironmentVariable + " and cannot be changed here."));
                }

                return;
            }

            if (SettingsField.ValuesEqual(parsed, field.Read(saved))) return;
            update.Changes.RemoveAll(c => c.Field == field);
            update.Changes.Add(new SettingsChange(field, parsed));
        }

        #endregion
    }
}

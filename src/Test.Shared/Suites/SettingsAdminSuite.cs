namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Net.Http;
    using System.Text.Json;
    using System.Threading;
    using System.Threading.Tasks;
    using Mux.Server.Administration;
    using Mux.Server.Exceptions;
    using Mux.Server.Models;
    using Test.Shared.Support;
    using Touchstone.Core;

    /// <summary>
    /// Touchstone suite for settings administration (ENDPOINT_SYNC_PLAN.md P3.3, audit rows BA-25 and BA-26): field
    /// metadata, per-field validation errors, secrets never overwritten by masks, environment-overridden fields read
    /// only, live and restart-required changes, and <c>POST /v3.0/api/restart</c>.
    /// </summary>
    public static class SettingsAdminSuite
    {
        #region Private-Members

        private const string Suite = "SettingsAdmin";
        private const string Key = "mux_SettingsAdminSuiteKey0123456789abc";

        #endregion

        #region Public-Methods

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(Suite, "Settings administration: metadata, validation, secrets, restart", new List<TestCaseDescriptor>
            {
                new TestCaseDescriptor(Suite, "FieldMetadata", "Fields carry type, apply mode, limits, allowed values, environment variable, and masked secrets", FieldMetadataAsync),
                new TestCaseDescriptor(Suite, "PerFieldErrors", "Every invalid field is reported with its path and code, and nothing is saved", PerFieldErrorsAsync),
                new TestCaseDescriptor(Suite, "SecretMasksIgnored", "A secret sent back as its mask or null keeps the stored value", SecretMasksIgnoredAsync),
                new TestCaseDescriptor(Suite, "EnvironmentOverridden", "A field set by an environment variable is reported and cannot be changed", EnvironmentOverriddenAsync),
                new TestCaseDescriptor(Suite, "LiveChangeApplies", "A live change is saved and applies to the running server at once", LiveChangeAppliesAsync),
                new TestCaseDescriptor(Suite, "RestartRequired", "Restart fields are saved, listed as pending, and restart answers 409 or 202", RestartRequiredAsync),
                new TestCaseDescriptor(Suite, "CatalogIntegrity", "Every catalog path is unique, has a description, and round-trips through settings.json", CatalogIntegrityAsync)
            });
        }

        #endregion

        #region Private-Methods

        private static async Task FieldMetadataAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            AdminApiResult fields = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/settings/fields", null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(200, fields.Status, "fields");
            MuxAssert.DoesNotContain(Key, fields.Text, "the key is never returned");
            MuxAssert.IsFalse(fields.Body.GetProperty("restartAvailable").GetBoolean(), "no host subscribed in the fixture");
            JsonElement port = Field(fields.Body, "rest.port");
            MuxAssert.AreEqual("integer", AdminApi.Str(port, "type"), "port type");
            MuxAssert.AreEqual("restart", AdminApi.Str(port, "applyMode"), "port applies on restart");
            MuxAssert.IsTrue(port.GetProperty("restartRequired").GetBoolean(), "restartRequired");
            MuxAssert.AreEqual(65535d, port.GetProperty("maximum").GetDouble(), "maximum");
            MuxAssert.AreEqual(f.Port, port.GetProperty("value").GetInt32(), "the value in effect");
            JsonElement key = Field(fields.Body, "rest.apiKey");
            MuxAssert.IsTrue(key.GetProperty("secret").GetBoolean(), "secret");
            MuxAssert.AreEqual(SettingsField.SecretSetMask, AdminApi.Str(key, "value"), "masked");
            MuxAssert.IsTrue(key.GetProperty("secretSet").GetBoolean(), "secretSet");
            MuxAssert.AreEqual("MUX_REST_APIKEY", AdminApi.Str(key, "environmentVariable"), "environment variable");
            JsonElement policy = Field(fields.Body, "defaultApprovalPolicy");
            MuxAssert.AreEqual("live", AdminApi.Str(policy, "applyMode"), "live");
            MuxAssert.AreEqual("general", AdminApi.Str(policy, "section"), "top-level fields are in general");
            MuxAssert.IsTrue(policy.GetProperty("allowedValues").GetArrayLength() >= 3, "allowed values");
            MuxAssert.AreEqual("rest", AdminApi.Str(Field(fields.Body, "rest.requestHistory.retentionDays"), "section"), "nested section");
        }

        private static async Task PerFieldErrorsAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            string before = ReadSettingsFile(f);
            string body = "{\"maxConcurrency\":\"many\",\"rest\":{\"port\":70000,\"hostname\":\"\"},\"defaultApprovalPolicy\":\"sometimes\",\"nope\":1,\"cloud\":{\"machineId\":\"x\"},\"toolTimeoutMs\":5000}";
            AdminApiResult patch = await AdminApi.CallAsync(f, HttpMethod.Patch, "/v3.0/api/settings", body, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(400, patch.Status, "refused");
            MuxAssert.AreEqual(ErrorCodes.ValidationFailed, AdminApi.Str(patch.Body, "code"), "ValidationFailed");
            Dictionary<string, string> errors = patch.Body.GetProperty("errors").EnumerateArray().ToDictionary(e => AdminApi.Str(e, "field"), e => AdminApi.Str(e, "code"));
            MuxAssert.AreEqual("InvalidType", errors["maxConcurrency"], "type");
            MuxAssert.AreEqual("OutOfRange", errors["rest.port"], "range");
            MuxAssert.AreEqual("Required", errors["rest.hostname"], "blank");
            MuxAssert.AreEqual("InvalidValue", errors["defaultApprovalPolicy"], "enum");
            MuxAssert.AreEqual("UnknownSetting", errors["nope"], "unknown");
            MuxAssert.AreEqual("ReadOnly", errors["cloud.machineId"], "read only");
            MuxAssert.IsFalse(errors.ContainsKey("toolTimeoutMs"), "valid fields are not errors");
            MuxAssert.AreEqual(before, ReadSettingsFile(f), "nothing saved when any field is invalid");

            AdminApiResult notJson = await AdminApi.CallAsync(f, HttpMethod.Patch, "/v3.0/api/settings", "{nope", ct).ConfigureAwait(false);
            MuxAssert.AreEqual(400, notJson.Status, "invalid JSON");
            MuxAssert.AreEqual("body", AdminApi.Str(notJson.Body, "field"), "body named");
            AdminApiResult array = await AdminApi.CallAsync(f, HttpMethod.Patch, "/v3.0/api/settings", "[1]", ct).ConfigureAwait(false);
            MuxAssert.AreEqual(400, array.Status, "an array is refused");
        }

        private static async Task SecretMasksIgnoredAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            string before = ReadSettingsFile(f);
            foreach (string mask in new string[] { "\"(set)\"", "\"(not set)\"", "null" })
            {
                AdminApiResult patch = await AdminApi.CallAsync(f, HttpMethod.Patch, "/v3.0/api/settings", "{\"rest\":{\"apiKey\":" + mask + "}}", ct).ConfigureAwait(false);
                MuxAssert.AreEqual(200, patch.Status, "accepted " + mask);
                MuxAssert.AreEqual(0, patch.Body.GetProperty("changed").GetArrayLength(), "no change for " + mask);
            }

            MuxAssert.AreEqual(before, ReadSettingsFile(f), "settings.json is not rewritten");
            AdminApiResult fields = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/settings/fields", null, ct).ConfigureAwait(false);
            MuxAssert.IsTrue(Field(fields.Body, "rest.apiKey").GetProperty("secretSet").GetBoolean(), "the key in effect is still set");
            AdminApiResult blank = await AdminApi.CallAsync(f, HttpMethod.Patch, "/v3.0/api/settings", "{\"rest\":{\"apiKey\":\"\"}}", ct).ConfigureAwait(false);
            MuxAssert.AreEqual(400, blank.Status, "a blank key is refused");
        }

        private static async Task EnvironmentOverriddenAsync(CancellationToken ct)
        {
            string? original = Environment.GetEnvironmentVariable("MUX_TELEMETRY_ENABLED");
            Environment.SetEnvironmentVariable("MUX_TELEMETRY_ENABLED", "false");
            try
            {
                using LocalServerFixture f = LocalServerFixture.Start(Key);
                AdminApiResult fields = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/settings/fields", null, ct).ConfigureAwait(false);
                JsonElement telemetry = Field(fields.Body, "telemetry.enabled");
                MuxAssert.IsTrue(telemetry.GetProperty("envOverridden").GetBoolean(), "reported as overridden");
                MuxAssert.IsFalse(telemetry.GetProperty("value").GetBoolean(), "the value in effect is the variable's");
                MuxAssert.IsFalse(Field(fields.Body, "observability.enabled").GetProperty("envOverridden").GetBoolean(), "others are not");
                AdminApiResult change = await AdminApi.CallAsync(f, HttpMethod.Patch, "/v3.0/api/settings", "{\"telemetry\":{\"enabled\":true}}", ct).ConfigureAwait(false);
                MuxAssert.AreEqual(400, change.Status, "refused");
                MuxAssert.AreEqual("EnvironmentOverridden", AdminApi.Str(change.Body.GetProperty("errors")[0], "code"), "code");
                AdminApiResult same = await AdminApi.CallAsync(f, HttpMethod.Patch, "/v3.0/api/settings", "{\"telemetry\":{\"enabled\":false}}", ct).ConfigureAwait(false);
                MuxAssert.AreEqual(200, same.Status, "sending the value in effect back is accepted");
                MuxAssert.AreEqual(0, same.Body.GetProperty("changed").GetArrayLength(), "and changes nothing");
                MuxAssert.DoesNotContain("\"telemetry\":{\"enabled\":false", ReadSettingsFile(f).Replace(" ", string.Empty).Replace("\n", string.Empty), "the override is never written to settings.json");
            }
            finally
            {
                Environment.SetEnvironmentVariable("MUX_TELEMETRY_ENABLED", original);
            }
        }

        private static async Task LiveChangeAppliesAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            AdminApiResult patch = await AdminApi.CallAsync(f, HttpMethod.Patch, "/v3.0/api/settings", "{\"rest\":{\"requestHistory\":{\"enabled\":false}},\"maxAgentIterations\":40}", ct).ConfigureAwait(false);
            MuxAssert.AreEqual(200, patch.Status, "saved " + patch.Text);
            MuxAssert.AreEqual("maxAgentIterations,rest.requestHistory.enabled", String.Join(",", patch.Body.GetProperty("changed").EnumerateArray().Select(e => e.GetString()).OrderBy(s => s, StringComparer.Ordinal)), "changed");
            MuxAssert.AreEqual(0, patch.Body.GetProperty("restartRequired").GetArrayLength(), "nothing waits for a restart");
            MuxAssert.IsFalse(f.Server.Admin.Running.RequestHistory.Enabled, "applied to the running server");
            MuxAssert.AreEqual(40, Field(patch.Body, "maxAgentIterations").GetProperty("value").GetInt32(), "the response shows the new value");
            MuxAssert.Contains("\"maxAgentIterations\": 40", ReadSettingsFile(f), "written to settings.json");
            await Task.Delay(200, ct).ConfigureAwait(false);
            AdminApiResult before = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/request-history", null, ct).ConfigureAwait(false);
            await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/audit", null, ct).ConfigureAwait(false);
            await Task.Delay(200, ct).ConfigureAwait(false);
            AdminApiResult after = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/request-history", null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(0, after.Body.GetProperty("totalCount").GetInt32(), "recording stopped at once");
            MuxAssert.AreEqual(before.Body.GetProperty("totalCount").GetInt32(), after.Body.GetProperty("totalCount").GetInt32(), "no new entries");
        }

        private static async Task RestartRequiredAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            AdminApiResult unavailable = await AdminApi.CallAsync(f, HttpMethod.Post, "/v3.0/api/restart", null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(409, unavailable.Status, "no host to restart");
            MuxAssert.AreEqual(AdministrationErrorCodes.RestartUnavailable, AdminApi.Str(unavailable.Body, "code"), "RestartUnavailable");

            int newPort = LocalServerFixture.FreeLoopbackPort();
            AdminApiResult patch = await AdminApi.CallAsync(f, HttpMethod.Patch, "/v3.0/api/settings", "{\"rest\":{\"port\":" + newPort + "}}", ct).ConfigureAwait(false);
            MuxAssert.AreEqual(200, patch.Status, "saved");
            MuxAssert.AreEqual("rest.port", patch.Body.GetProperty("restartRequired")[0].GetString(), "restart required");
            MuxAssert.AreEqual(f.Port, f.Server.Admin.Running.Port, "the running server keeps its port");
            AdminApiResult fields = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/settings/fields", null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual("rest.port", fields.Body.GetProperty("pendingRestart")[0].GetString(), "pending");
            MuxAssert.IsTrue(Field(fields.Body, "rest.port").GetProperty("pendingRestart").GetBoolean(), "pending on the field");

            int raised = 0;
            f.Server.Admin.RestartRequested += (s, e) => Interlocked.Increment(ref raised);
            AdminApiResult accepted = await AdminApi.CallAsync(f, HttpMethod.Post, "/v3.0/api/restart", null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(202, accepted.Status, "accepted");
            MuxAssert.IsTrue(accepted.Body.GetProperty("accepted").GetBoolean(), "accepted flag");
            MuxAssert.AreEqual("rest.port", accepted.Body.GetProperty("pendingRestart")[0].GetString(), "the changes it applies");
            AdminApiResult again = await AdminApi.CallAsync(f, HttpMethod.Post, "/v3.0/api/restart", null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(202, again.Status, "a second request is accepted");
            DateTime deadline = DateTime.UtcNow.AddSeconds(3);
            while (Volatile.Read(ref raised) == 0 && DateTime.UtcNow < deadline) await Task.Delay(25, ct).ConfigureAwait(false);
            await Task.Delay(400, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(1, Volatile.Read(ref raised), "the host is asked once");
        }

        private static Task CatalogIntegrityAsync(CancellationToken ct)
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Mux.Core.Models.MuxSettings settings = new Mux.Core.Models.MuxSettings();
            foreach (SettingsField field in SettingsCatalog.All)
            {
                MuxAssert.IsTrue(seen.Add(field.Path), field.Path + " is unique");
                MuxAssert.IsTrue(field.Description.Length > 0, field.Path + " has a description");
                MuxAssert.IsFalse(SettingsCatalog.IsReadOnly(field.Path), field.Path + " is not read only");
                object? value = field.Read(settings);
                field.Write(settings, value);
                MuxAssert.IsTrue(SettingsField.ValuesEqual(value, field.Read(settings)), field.Path + " round-trips");
            }

            foreach (SettingsField field in SettingsCatalog.All)
            {
                if (field.Type == SettingsFieldTypeEnum.String) field.Write(settings, "sample");
                if (field.Type == SettingsFieldTypeEnum.Integer) field.Write(settings, (long)(field.Maximum ?? 1));
            }

            string json = JsonSerializer.Serialize(settings);
            using JsonDocument document = JsonDocument.Parse(json);
            foreach (SettingsField field in SettingsCatalog.All)
            {
                JsonElement node = document.RootElement;
                foreach (string part in field.Path.Split('.'))
                {
                    MuxAssert.IsTrue(node.TryGetProperty(part, out node), field.Path + " exists in settings.json");
                }
            }

            return Task.CompletedTask;
        }

        private static JsonElement Field(JsonElement body, string path)
        {
            foreach (JsonElement field in body.GetProperty("fields").EnumerateArray())
            {
                if (AdminApi.Str(field, "path") == path) return field;
            }

            throw new InvalidOperationException("No field " + path + ".");
        }

        private static string ReadSettingsFile(LocalServerFixture f)
        {
            string path = Path.Combine(f.ConfigDirectory, "settings.json");
            return File.Exists(path) ? File.ReadAllText(path) : string.Empty;
        }

        #endregion
    }
}

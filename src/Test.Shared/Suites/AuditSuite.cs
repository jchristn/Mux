namespace Test.Shared.Suites
{
    using System;
    using System.Collections.Generic;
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
    /// Touchstone suite for the audit log (ENDPOINT_SYNC_PLAN.md P3.3, audit rows BA-28 and AUTH-8): sign-in and
    /// sign-out, failed authentication, rate limiting, denials, key and settings changes, restart, endpoint sync unlock,
    /// the four audit routes, and the per-source denial limiter.
    /// </summary>
    public static class AuditSuite
    {
        #region Private-Members

        private const string Suite = "Audit";
        private const string Key = "mux_AuditSuiteKey0123456789abcdefghijk";

        #endregion

        #region Public-Methods

        /// <summary>
        /// Builds the suite descriptor.
        /// </summary>
        /// <returns>A <see cref="TestSuiteDescriptor"/>.</returns>
        public static TestSuiteDescriptor Create()
        {
            return new TestSuiteDescriptor(Suite, "Audit: security events, routes, and limits", new List<TestCaseDescriptor>
            {
                new TestCaseDescriptor(Suite, "SignInAndOut", "Successful and failed sign-in and sign-out are recorded with the request id, scheme, and source", SignInAndOutAsync),
                new TestCaseDescriptor(Suite, "FailedAuth", "401s are recorded with missing_credential or invalid_credential, and the credential is never stored", FailedAuthAsync),
                new TestCaseDescriptor(Suite, "RateLimitedAndDenied", "429 lockouts and 403 refusals are recorded as denied", RateLimitedAndDeniedAsync),
                new TestCaseDescriptor(Suite, "SettingsAndKeyChanges", "Settings changes record the changed paths and a key change records auth.key_changed, never the values", SettingsAndKeyChangesAsync),
                new TestCaseDescriptor(Suite, "RestartAndSyncUnlock", "Restart and endpoint sync unlock attempts are recorded", RestartAndSyncUnlockAsync),
                new TestCaseDescriptor(Suite, "Routes", "List (paged, filtered by type prefix and result), read, delete, and delete by filter, which is itself audited", RoutesAsync),
                new TestCaseDescriptor(Suite, "DenialLimiter", "Denials are capped per source per minute so a flood cannot fill the log", DenialLimiterAsync)
            });
        }

        #endregion

        #region Private-Methods

        private static async Task SignInAndOutAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            AdminApiResult bad = await AdminApi.CallAsync(f, HttpMethod.Post, "/v3.0/api/session", "{\"ApiKey\":\"wrong-key\"}", null, null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(401, bad.Status, "wrong key refused");
            string? cookie = await f.SignInAsync("{\"ApiKey\":\"" + Key + "\"}", ct).ConfigureAwait(false);
            MuxAssert.IsNotNull(cookie, "signed in");
            AdminApiResult signOut = await AdminApi.CallAsync(f, HttpMethod.Delete, "/v3.0/api/session", null, null, new Dictionary<string, string> { ["Cookie"] = cookie! }, ct).ConfigureAwait(false);
            MuxAssert.IsTrue(signOut.Status < 300, "signed out");

            JsonElement? failed = await AdminApi.WaitForItemAsync(f, "/v3.0/api/audit?eventType=auth.sign_in&result=failure", i => true, ct).ConfigureAwait(false);
            MuxAssert.IsNotNull(failed, "failed sign-in recorded");
            MuxAssert.AreEqual(bad.RequestId, AdminApi.Str(failed!.Value, "requestId"), "the request id ties the record to the call");
            MuxAssert.AreEqual("invalid_credential", AdminApi.Str(failed.Value, "reason"), "reason");
            MuxAssert.AreEqual("127.0.0.1", AdminApi.Str(failed.Value, "sourceIp"), "source");
            MuxAssert.DoesNotContain("wrong-key", failed.Value.GetRawText(), "the attempted key is never stored");
            JsonElement? ok = await AdminApi.WaitForItemAsync(f, "/v3.0/api/audit?eventType=auth.sign_in&result=success", i => true, ct).ConfigureAwait(false);
            MuxAssert.IsNotNull(ok, "successful sign-in recorded");
            MuxAssert.IsTrue(AdminApi.Str(ok!.Value, "id").StartsWith("aud_", StringComparison.Ordinal), "PrettyId with the aud_ prefix");
            JsonElement? outRecord = await AdminApi.WaitForItemAsync(f, "/v3.0/api/audit?eventType=auth.sign_out", i => true, ct).ConfigureAwait(false);
            MuxAssert.IsNotNull(outRecord, "sign-out recorded");
            MuxAssert.AreEqual("session", AdminApi.Str(outRecord!.Value, "authScheme"), "signed out with the session");
            MuxAssert.AreEqual("local-user", AdminApi.Str(outRecord.Value, "principal"), "principal");
        }

        private static async Task FailedAuthAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/request-history", null, null, null, ct).ConfigureAwait(false);
            await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/request-history", null, "mux_wrong_value_abcdef", null, ct).ConfigureAwait(false);
            JsonElement? missing = await AdminApi.WaitForItemAsync(f, "/v3.0/api/audit?eventType=auth.failure", i => AdminApi.Str(i, "reason") == "missing_credential", ct).ConfigureAwait(false);
            JsonElement? invalid = await AdminApi.WaitForItemAsync(f, "/v3.0/api/audit?eventType=auth.failure", i => AdminApi.Str(i, "reason") == "invalid_credential", ct).ConfigureAwait(false);
            MuxAssert.IsNotNull(missing, "missing credential recorded");
            MuxAssert.IsNotNull(invalid, "invalid credential recorded");
            MuxAssert.AreEqual(401, invalid!.Value.GetProperty("statusCode").GetInt32(), "status");
            MuxAssert.AreEqual("/v3.0/api/request-history", AdminApi.Str(invalid.Value, "path"), "path");
            AdminApiResult all = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/audit?pageSize=100", null, ct).ConfigureAwait(false);
            MuxAssert.DoesNotContain("mux_wrong_value_abcdef", all.Text, "the presented credential is never stored");
            MuxAssert.DoesNotContain(Key, all.Text, "the key is never stored");
        }

        private static async Task RateLimitedAndDeniedAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            for (int i = 0; i < 10; i++) await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/sessions", null, "wrong-" + i, null, ct).ConfigureAwait(false);
            AdminApiResult blocked = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/sessions", null, Key, null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(429, blocked.Status, "locked out");
            Dictionary<string, string> preflight = new Dictionary<string, string> { ["Origin"] = "https://evil.example", ["Access-Control-Request-Method"] = "GET" };
            AdminApiResult refused = await AdminApi.CallAsync(f, HttpMethod.Options, "/v3.0/api/endpoints", null, null, preflight, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(403, refused.Status, "unlisted origin refused");

            List<AuditRecord> records = await ReadAllAsync(f, ct).ConfigureAwait(false);
            AuditRecord? limited = records.FirstOrDefault(r => r.EventType == AuditEventTypes.AuthRateLimited);
            MuxAssert.IsNotNull(limited, "429 recorded");
            MuxAssert.AreEqual(AuditRecorder.Denied, limited!.Result, "denied");
            MuxAssert.AreEqual("too_many_failures", limited.Reason, "reason");
            AuditRecord? denied = records.FirstOrDefault(r => r.EventType == AuditEventTypes.AccessDenied);
            MuxAssert.IsNotNull(denied, "403 recorded");
            MuxAssert.AreEqual("OPTIONS", denied!.Method, "the refused preflight");
        }

        private static async Task SettingsAndKeyChangesAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            AdminApiResult patch = await AdminApi.CallAsync(f, HttpMethod.Patch, "/v3.0/api/settings", "{\"maxConcurrency\":7,\"rest\":{\"apiKey\":\"mux_ReplacementKey0123456789abcdef\"}}", ct).ConfigureAwait(false);
            MuxAssert.AreEqual(200, patch.Status, "settings saved " + patch.Text);
            JsonElement? update = await AdminApi.WaitForItemAsync(f, "/v3.0/api/audit?eventType=settings.update", i => true, ct).ConfigureAwait(false);
            MuxAssert.IsNotNull(update, "settings change recorded");
            MuxAssert.Contains("maxConcurrency", AdminApi.Str(update!.Value, "detail"), "changed path listed");
            MuxAssert.Contains("rest.apiKey", AdminApi.Str(update.Value, "detail"), "changed key path listed");
            MuxAssert.AreEqual(patch.RequestId, AdminApi.Str(update.Value, "requestId"), "request id");
            JsonElement? key = await AdminApi.WaitForItemAsync(f, "/v3.0/api/audit?eventType=auth.key_changed", i => true, ct).ConfigureAwait(false);
            MuxAssert.IsNotNull(key, "key change recorded");
            AdminApiResult all = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/audit?pageSize=100", null, ct).ConfigureAwait(false);
            MuxAssert.DoesNotContain("mux_ReplacementKey", all.Text, "the new key is never stored");

            AdminApiResult same = await AdminApi.CallAsync(f, HttpMethod.Patch, "/v3.0/api/settings", "{\"maxConcurrency\":7}", ct).ConfigureAwait(false);
            MuxAssert.AreEqual(0, same.Body.GetProperty("changed").GetArrayLength(), "no change");
            AdminApiResult count = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/audit?eventType=settings.update", null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(1, count.Body.GetProperty("totalCount").GetInt32(), "an unchanged save is not audited");
        }

        private static async Task RestartAndSyncUnlockAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            int raised = 0;
            f.Server.Admin.RestartRequested += (s, e) => Interlocked.Increment(ref raised);
            AdminApiResult restart = await AdminApi.CallAsync(f, HttpMethod.Post, "/v3.0/api/restart", null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(202, restart.Status, "restart accepted");
            JsonElement? record = await AdminApi.WaitForItemAsync(f, "/v3.0/api/audit?eventType=server.restart", i => true, ct).ConfigureAwait(false);
            MuxAssert.IsNotNull(record, "restart recorded");
            AdminApiResult unlock = await AdminApi.CallAsync(f, HttpMethod.Post, "/v3.0/api/endpoint-sync/unlock", "{}", ct).ConfigureAwait(false);
            JsonElement? sync = await AdminApi.WaitForItemAsync(f, "/v3.0/api/audit?eventType=sync.", i => AdminApi.Str(i, "requestId") == unlock.RequestId, ct).ConfigureAwait(false);
            MuxAssert.IsNotNull(sync, "sync unlock attempt recorded under the sync. prefix");
            MuxAssert.AreEqual(unlock.Status < 400 ? AuditRecorder.Success : AuditRecorder.Failure, AdminApi.Str(sync!.Value, "result"), "result follows the status");
        }

        private static async Task RoutesAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            for (int i = 0; i < 4; i++) await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/audit", null, "wrong-" + i, null, ct).ConfigureAwait(false);
            await AdminApi.CallAsync(f, HttpMethod.Post, "/v3.0/api/session", "{\"ApiKey\":\"" + Key + "\"}", null, null, ct).ConfigureAwait(false);
            JsonElement? waited = await AdminApi.WaitForItemAsync(f, "/v3.0/api/audit?eventType=auth.sign_in", i => true, ct).ConfigureAwait(false);
            MuxAssert.IsNotNull(waited, "records written");

            AdminApiResult page = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/audit?eventType=auth.&result=failure&pageSize=3&sortBy=createdUtc&sortDir=desc", null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(200, page.Status, "list");
            MuxAssert.AreEqual(4, page.Body.GetProperty("totalCount").GetInt32(), "four failures under auth.");
            MuxAssert.AreEqual(2, page.Body.GetProperty("totalPages").GetInt32(), "two pages");
            MuxAssert.AreEqual(3, page.Body.GetProperty("items").GetArrayLength(), "page size");

            string id = AdminApi.Str(page.Body.GetProperty("items")[0], "id");
            AdminApiResult read = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/audit/" + id, null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(200, read.Status, "read");
            MuxAssert.AreEqual(AuditEventTypes.AuthFailure, AdminApi.Str(read.Body, "eventType"), "event type");
            AdminApiResult deleted = await AdminApi.CallAsync(f, HttpMethod.Delete, "/v3.0/api/audit/" + id, null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(204, deleted.Status, "delete");
            AdminApiResult gone = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/audit/" + id, null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(404, gone.Status, "gone");
            MuxAssert.AreEqual(ErrorCodes.NotFound, AdminApi.Str(gone.Body, "code"), "ErrorResponse");

            AdminApiResult byFilter = await AdminApi.CallAsync(f, HttpMethod.Delete, "/v3.0/api/audit?eventType=auth.failure", null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(3, byFilter.Body.GetProperty("deletedCount").GetInt32(), "the other three deleted");
            JsonElement? trail = await AdminApi.WaitForItemAsync(f, "/v3.0/api/audit?eventType=audit.delete", i => true, ct).ConfigureAwait(false);
            MuxAssert.IsNotNull(trail, "deleting audit records is itself audited");

            AdminApiResult badResult = await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/audit?result=maybe", null, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(400, badResult.Status, "unknown result refused");
            MuxAssert.AreEqual("result", AdminApi.Str(badResult.Body, "field"), "field named");
        }

        private static async Task DenialLimiterAsync(CancellationToken ct)
        {
            using LocalServerFixture f = LocalServerFixture.Start(Key);
            f.Server.Admin.Audit!.DenialsPerSourcePerMinute = 3;
            for (int i = 0; i < 6; i++) await AdminApi.CallAsync(f, HttpMethod.Get, "/v3.0/api/endpoints", null, null, null, ct).ConfigureAwait(false);
            await Task.Delay(300, ct).ConfigureAwait(false);
            List<AuditRecord> records = await ReadAllAsync(f, ct).ConfigureAwait(false);
            MuxAssert.AreEqual(3, records.Count(r => r.EventType == AuditEventTypes.AuthFailure), "capped at three a minute for the source");
        }

        private static async Task<List<AuditRecord>> ReadAllAsync(LocalServerFixture f, CancellationToken ct)
        {
            await Task.Delay(200, ct).ConfigureAwait(false);
            PagedResult<AuditRecord> page = await f.Server.Admin.Audit!.Store.ListAsync(new AuditFilter(), new ListQuery { PageSize = 1000 }, ct).ConfigureAwait(false);
            return page.Items;
        }

        #endregion
    }
}
